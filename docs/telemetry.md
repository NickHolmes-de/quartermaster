# The Game's Telemetry

Star Citizen's local telemetry service: how it is switched on, what it streams, the actions it takes, and how its definitions are found. CIG has not documented it. Players found it, and what is known comes from their projects, chiefly 7Hills Link's notes (`docs/TELEMETRY.md` in `TheBanjolorian/7hills-link`), tested against LIVE and PTU in November 2026. The app builds on it under ADR 0003, and speaks to it under ADR 0004. The definitions have been read out of LIVE and PTU executables ("The Definitions"). The stream was read on 4.10 LIVE 4.10.201.48085, over a ten-minute session on foot, seated in a ship, flying and landing. What it showed is marked "seen on LIVE".

## Status by Build

| Build | Stream | Actions |
|---|---|---|
| 4.10.3 LIVE, as others found it | Yes | No |
| 4.10 LIVE 4.10.201.48085, seen on LIVE | Yes, 17 frames a second | No: `ListTriggerableActions` answers `UNIMPLEMENTED` |
| 5.0 PTU, up to 5.0.202.35026 | Yes | Yes |
| 5.0 PTU 5.0.202.35026 | No: the service does not start | No |
| 5.0 PTU 5.0.202.46035 | Not tried | Not tried; its definitions have them |

The API is still in 5.0.202.35026's files, so it is expected back. Any patch can change or remove it, so this table is checked after each one.

## Switching It On

Two things, both read only when the game starts, so the RSI Launcher is quit fully (tray icon, then Quit) and the game started again:

- **Lines in `user.cfg`** in the channel's folder (`StarCitizen\LIVE\user.cfg`, created if missing). Each channel has its own file.

  ```text
  grpc.client.server.enabled = 1
  grpc.client.server.port = 50051
  server.game.telemetry.enabled = 1
  server.game.telemetry.trigger.actions.enabled = 1
  ```

  The last line is needed only for actions.
- **The environment variable** `GRPC_CLIENT_SERVER_ENABLED=true` for the Windows user (`setx GRPC_CLIENT_SERVER_ENABLED true`). On 4.10 LIVE this alone starts the server.

**The port**: 4.10 LIVE ignores `grpc.client.server.port` and listens on **2942**. Seen on LIVE: with 50051 in `user.cfg`, nothing answered on 50051, and 2942 answered. So the app tries the port in `user.cfg` first, then 2942. The server listens on `127.0.0.1` only, with no authentication.

**When it answers**: seen on LIVE, with both the lines and the variable set, neither port answered until about a minute after the game's process started. Then the service answered and sent its first frame at once, so the server seems to start only when the player is loaded in.

## The Setup Check

The app checks whether telemetry is switched on, and adds what is missing on the player's click, never on its own (ADR 0003). The code is `TelemetrySetup`, `UserConfig` and `UserEnvironment` in `src/Quartermaster.Game.Telemetry/Setup/`. Whatever shows the result to the player is a front end, which this phase does not have yet.

- **What it reads**: the `user.cfg` of the channel found (`docs/game.md` "The Folder and the Channel"), and the user's `GRPC_CLIENT_SERVER_ENABLED` in `HKCU\Environment`.
- **Its folder** is the game detection's `Install` (`docs/game.md` "Finding the Running Game"), passed as a function, so that the check always reads the folder last seen.
- **A line is in effect** when the setting's last line gives it its value, as the game takes a setting's last line: a later `= 0` turns it off. The port is in effect whatever valid port it names, since 4.10 LIVE listens on 2942 anyway. A comment (`;`, `#`, `--`) is no line, a name matches whatever its case, and a value ends at a space, a tab or a `;`. The variable is in effect when it is `true`, whatever its case.
- **When it runs**: `Check()` reads one small file and one registry value, so it runs on the dispatcher. `GameChanged(running)` is called at the game's start and stop (the detection's `Changed`), and checks again only while something shows the setup.
- **Adding**: `Add()` appends the missing lines to the end of `user.cfg`, creating it when it is missing, then sets the variable for the user when it is not `true`.
  - **Every other line stays as it was**: the lines are appended, so that every byte of the file is kept. They take the file's line ends (CRLF when it has none) and its encoding from its byte order mark, and start on a new line when the file does not end with one.
  - **The variable** is set with `Environment.SetEnvironmentVariable` for the user, which writes `HKCU\Environment` and broadcasts `WM_SETTINGCHANGE`, as `setx` does. The broadcast can wait on a window that does not answer, so the adding runs off the dispatcher, and posts its result back.
  - **Afterwards** `RestartNeeded` is true until the game next starts, since the game reads these only at its start.
  - **A failure**, such as a `user.cfg` that can't be written, is kept in `AddError` with its reason, and is a `WARN` line in the log. An unexpected exception is kept the same way, and is an `ERROR` line with its type and the method that raised it (DATA-6). Either way the adding posts its result back from a `finally`, so that the setup never stays adding. The log has each change it made, with no path or value.
- **Answering**: the service has answered once the stream's call has, since the game started (`TelemetryConnection.Answered`); it no longer has at the game's stop.
- **The state** (`TelemetryStatus`): answering when the service has answered, whatever the check found, since 4.10 LIVE answers with the variable alone; else switched on when nothing is missing; else neither. Unknown while no folder is known.

## The Service

`sc.game.telemetry.v1.GameTelemetryService`, gRPC over HTTP/2 without TLS. Server reflection is off.

| Method | Kind | What it does |
|---|---|---|
| `TelemetryStream` | server streaming | Sends `TelemetryStreamResponse` frames, about 17 a second, once the player is loaded in |
| `ListTriggerableActions` | unary | Lists the actions the build takes: `action_name`, `category`, `holdable` |
| `TriggerGameAction` | unary | Runs one action: `action_name`, and `hold_ms` for an action that can be held |

On 4.10 LIVE the definitions have only `TelemetryStream`, and the service answers `ListTriggerableActions` with `UNIMPLEMENTED`, so it takes no actions.

A frame has the parts `actor`, `vehicle`, `weapons`, `events`, `turret` and `force_feedback`, and on 5.0 also `header` (a sequence number and the game's time) and `game`. Seen on LIVE: 16.95 frames a second, 284 bytes on average and 665 at most; `turret` and `force_feedback` were never sent; no field was missing from the definitions.

## The Connection

The app's client is its own, with no package (ADR 0004). The code is in `src/Quartermaster.Game.Telemetry/`: `Grpc/` holds the gRPC layer, and `TelemetryClient`, `TelemetryPorts` and `TelemetryConnection` build on it.

- **The transport**: `GrpcClient` posts to `http://127.0.0.1:<port>/<service>/<method>` with HTTP/2 over plain TCP (`RequestVersionExact`), `content-type: application/grpc` and `te: trailers`. A request and each response carry gRPC's 5-byte prefix: a compression flag, always 0, and the length, big-endian (`GrpcFraming`). A compressed message, a body that ends inside a message, and a message over 4 MB are errors. The request is kept until its response has been read to the end, a stream's included. It is framed in one buffer and sent from it (`ReadOnlyMemoryContent`), and each method's path is a `Uri` made once (`TelemetryClient`), so that a call copies its request once and builds no path.
- **The answer**: the status is `grpc-status` in the trailers, or in the headers when the server sends no body, with `grpc-message` percent-decoded (`GrpcStatus`). A status other than OK, a missing one and an HTTP status other than 200 throw `GrpcException`. A server that is not there throws `HttpRequestException`. The connection waits at most 2 s.
- **The methods**: `TelemetryClient` calls `TelemetryStream` and `ListTriggerableActions` with empty requests, the latter only when the build's definitions have it, decoding its `actions` by field name. `TriggerGameAction` gets `action_name`, and `hold_ms` for a hold, each field found by name, and its reply's `status` is named by its enum value, without `TRIGGER_GAME_ACTION_STATUS_`. The reply's `message` is not read, so that none of the game's text reaches the log.
- **Answered** (`TelemetryConnection.Answered`) gives the build's schema and the port each time the stream answers.
- **The ports**: the last valid `grpc.client.server.port` in the channel's `user.cfg`, then 2942 (`TelemetryPorts`), read as "The Setup Check" reads a line.
- **Its life**: `Start(install)` runs it for one install, and `Stop()` ends it; `TelemetryRun` calls them ("The Run"). `Start` for the install that runs already keeps the run, and one for another install stops it first. It loads the build's definitions; without a stream in them it logs that once and does nothing more, and a later `Start` for the same install keeps that ended run, since the build has no stream for as long as it is installed. A run that failed outside a stream (the definitions not loading, or a fault in the connection's own code, logged as `ERROR`) has ended, and the next `Start` for the same install starts a new one, so that it starts again without a change of install. Otherwise it calls the stream on each port in turn, and the first that answers is used. While none answers, or after the stream ends or breaks off, it tries again every 5 s. A stream that ends at a fault (a refused or unreadable message, a status other than OK, or an exception in the code that takes a frame) ends only that stream (GAME-7). The wait after it doubles with each fault in a row, from 10 s up to 2 minutes (`FaultDelay`), and goes back to 5 s once a stream ends without a fault.
- **Its thread**: it runs off the dispatcher, and holds no state there. It hands each frame, with the build's schema, to `TelemetryFeed` ("The Feed"), and says when a call that answered has ended (`StreamEnded`). A `StreamEnded` subscriber that throws is logged as `ERROR` by the exception's type (DATA-6), and the run goes on, as the game-state layer's subscriptions do.
- **The app's log** has each change and no value: the service not answering (once, until it answers), answering on a port, the first frame, and the end of the stream with the number of frames and the reason. A connection that breaks off is `INFO`, since it does when the game quits, about 2 s before the app reports its stop. A bad answer or a broken frame is `WARN`.

## The Run

`TelemetryRun` runs on the dispatcher, and starts and stops the connection so that the stream is read only while it is needed (`docs/brief.md` "Runs on Its Own").

- **It runs the stream** while the game runs (the install is known) and something needs it: a subscriber to a signal other than `game_status`, which the process gives, or to a reading, or a part that needs the service to answer once, for the list of actions or to show that it answers.
- **It stops the stream** when the game stops, at once, and when the last subscriber that needs it has gone, after `Linger` (5 s), so that a subscriber that is replaced does not stop and connect it again.
- **It looks again** at each change of the layer's subscriptions (`GameStateLayer.SubscriptionsChanged`), and whenever `Update()` is called. The app calls it when the game detection raises `Changed`, since that changes the install, and when the list of actions becomes known.
- **It starts a failed run again**: each look that finds the stream needed calls `Start`, and a run that failed has ended ("The Connection"), so the next change of the subscriptions or of the game's state starts it again.

## The Feed

`TelemetryFeed` decodes the stream's frames off the dispatcher and posts to it only what changed, so that 17 frames a second cost it nothing while nothing shown changes. The connection calls it from its own thread, and a lock keeps a run that is stopping apart from the next.

- **A frame's life**: the gRPC reader (`GrpcFrameReader`) reads each frame into one buffer it reuses, growing it to the longest frame, so that a frame costs no allocation. The connection hands the feed a `ReadOnlySpan<byte>` of that buffer, valid only during the call: the next read writes over it. The feed decodes the frame before it returns and posts only what it decoded, never the frame. A span can't be kept past the call, so no part can read a frame after the next read by mistake. The unary calls, the actions' list and an action's result, copy their response, since they keep it.
- **A new schema** (a new build or a new run) makes a new `FrameDecoders`: the tree of field numbers, the three decoders, the gate and the buffers they reuse, all built from that schema. So it forgets the last frame and what the gate published. They are built first and published with the schema together, so that no frame is decoded with a set half-built or built for the last schema. When one can't be built from the schema, the log says so once, by the exception's type (DATA-6), and the build's frames are skipped: its telemetry is degraded, and the other sources stand in (ADR 0003).
- **One walk** (`FrameTree`): each decoder, as it is built, resolves its fields by name and registers their numbers in the schema's tree. The tree has a node for each message on a field's path, from the frame's root down, and on each node the leaves read there. A leaf is a varint, a number of a given type, or a text. Each frame is then walked once from its root, by the schema, so that each field's tag is read once. The walk enters every message the schema names, to count what it does not recognise, and keeps a leaf's value only where the tree holds one. The decoders then read their values from the walk's results (`FrameValues`), never from the frame.
  - **The last occurrence** of a message counts, as a protobuf reader takes it. Entering an occurrence of a node clears everything an earlier occurrence wrote under it, so that only the last stands. A leaf's last occurrence on its wire type is kept; one on another wire type is skipped.
  - **A part is sent** when its node was entered. A field missing inside a part that is sent reads as its default, as before.
  - **A count's items** (the countermeasures) form a node entered once per item. As an item ends, the count takes its `amount` if its `type` is the one asked for, so that the last item of that type stands, and 0 while none is.
  - **A text** is kept as where it lies in the frame, and is made a string only by the fact that reads it, before the feed returns.
  - **The results** are arrays the tree reuses, one per kind of leaf, so that a walk allocates nothing. So a tree is walked by one thread at a time: the feed walks it under its lock.
- **The signals** are decoded with `TelemetrySignals` into an array indexed like their resolved fields, and compared with the last frame's array. Only when a signal's state differs, and for the first frame, is a dictionary of the states made and posted.
- **The readings** are decoded with `TelemetryReadings` into an array indexed like their resolved fields, whose names `TelemetryReadings.Readings` gives in the same order. The `ReadingGate` is built per schema with that index. It writes each reading that changed enough ("Readings") into a buffer of `ReadingChange(Index, Value)` that is reused, and only when one did is a copy of them posted. `TelemetrySignalSource.ApplyReadings` takes the names with the changes, and joins each name to its value on the dispatcher.
- **The facts** are decoded with `TelemetryFacts`: what the signals and readings do not give, for the ledger's context. They are the movement state (`actor.state.locomotion`) and the crew role (`actor.state.crew_role`) under the game's own names without the enum's prefix (`SEATED`, `PILOT`; the first value, which means missing, is unknown, and a value the schema lacks is its number), the ship's class (`vehicle.state.class_name`, never the instance's `name`), and the ship's `is_landed` and `powerplants`, which are false when missing inside a `vehicle` part and unknown without one. On 5.0 the tracked contract is a fact too, found by the field names `title`, `giver`, `objectives_done` and `objectives_total` in `actor.tracked_contract`, which are the docs' wording and not yet seen in a stream (#45). A frame whose facts differ from the last frame's, and the first, is posted. The ship's class and the contract's title and giver are made strings only when their bytes differ from the last frame's, which each keeps in a buffer that only grows, and the tracked contract is a value, not an object, so that the same facts cost no allocation.
- **Resolving a schema's fields** allocates little too: a dotted path is split as a span and its names looked up through the fields' alternate lookup (`ProtoSchema.FieldPath`), the path to a leaf's message is passed to the tree from the stack (`FrameTree.ParentNumbers`), and an enum's shared prefix is given as a length (`EnumNames.CommonPrefixLength`).
- **The posted work** calls the facts' callback first, so that a record written for a reading of the same frame has the context of that frame, then `TelemetrySignalSource`, which publishes into the game-state layer as the most trusted source (`docs/game.md` "The Game-State Layer"). It is the only one that sets readings.
- **What a frame allocates**: nothing, while it changes nothing posted. What is posted is allocated only when it is posted: the posted work, the signals' dictionary and the copy of the reading changes. These stay, since they leave the connection's thread for the dispatcher, and the connection's thread reuses its buffers for the next frame before the dispatcher runs. The posting is a method of its own, so that what the posted work captures is not made for a frame that posts nothing. A signal's value that its enum lacks is the one exception: its number is made a string in each frame that sends it.
- **What is not recognised** (GAME-10): each frame's fields that the build's definitions don't name, or whose wire type isn't their type's, at any depth, are counted in the same walk without reading their values. The decoders skip them. `UnrecognisedFields.Count` (`Decoding/`) counts a message's alone, with a tree that holds no leaf.
- **`Ended()`** is called when a call that answered has ended. It releases the signals and turns the readings unknown. It writes the stream's number of frames and of fields not recognised to the app's log, as counts only, and starts the counts afresh.

## What the Stream Holds

Paths are the protobuf field names. "Seen on LIVE" is a session on 4.10.201.48085; the rest is what others saw. A part marked 5.0 is in the 5.0 definitions only, not in 4.10 LIVE's.

**A field at its default is left out.** protobuf (proto3) sends no false flag, no 0, no empty string and no enum at its first value. So inside a part that is sent, a missing field means its default, never "unknown": a power flag goes missing when the system is off, `is_landed` is there only while landed, and `boost.engaged` only while boosting. A missing part, such as `vehicle` on foot, means the part has nothing to report.

**The player**, in every frame:

- Movement state: `actor.state.locomotion`. Seen on LIVE: `ON_FOOT` and `SEATED`. Seat and crew role, only while seated: `actor.state.seat_name`, `.crew_role` (`PILOT` seen).
- aUEC balance: `actor.state.uec_balance`.
- Vitals, each a `Gauge` of `current` and `max`: `actor.vitals.health`, `.oxygen`, `.hunger`, `.thirst`, `.body_temperature`. Seen on LIVE: health, hunger and thirst out of 100, oxygen out of 1, body temperature 36.5 out of 100. Hunger and thirst fall slowly, and change in almost every frame. Also, each a plain `float`: `.heart_rate` in beats a minute (59 to 113 seen), `.pressure` (1 seen) and `.gravity` (about 1). `.intoxication_level` was not seen, so it was 0.
- Surroundings: `actor.environment.external_temperature` (°C), `.breathable_atmosphere`. `.ambient_radiation_rate` was not seen, so it was 0.

**The ship**, only while seated. Seen on LIVE: the `vehicle` part came about 6 s after `locomotion` turned `SEATED`, and went in the same frame as the event of leaving the seat.

- Identity: `vehicle.state.name` (unique per ship instance, the same for its whole crew), `.class_name`, `.type` (`VEHICLE_TYPE_SPACESHIP` seen). `.manufacturer` was not seen.
- Lights: `vehicle.state.lights_enabled`. Not seen on LIVE, which means off, since a true flag would be sent.
- Hull health (overall only), 5.0: `vehicle.state.health`.
- Master mode and quantum spool, 5.0: `vehicle.state.master_mode.mode` (navigation, SCM, stealth), `.spooled`.
- Shields, 5.0: `vehicle.state.shields.level`, `.faces[]`.
- Power, one flag per system: `vehicle.state.power.powerplants`, `engines`, `weapons`, `coolers`, `life_support`, `sensors`, `shield_generators`, `shield_emitters`, `gravity_generators`. Seen on LIVE: each but `gravity_generators`. The flags went missing (off) when the ship powered down, and the two shield flags when only the shields went off.
- Warning lights: `vehicle.state.annunciators.*`, with the keys `pwr`, `wpn`, `thr`, `shld`, `cool`, `qdrv`, `radr`, `prox`, `hit`, `misl`. Each is `NOMINAL` or `OFF`, or `MINOR_ON` or `MAJOR_ON` when lit; all four were seen on LIVE. The definitions also have `MINOR_FLASHING` and `MAJOR_FLASHING`, not seen. `prox` changed most, 16 times in ten minutes of flight.
- Gear, VTOL, landed: `vehicle.state.flight.state.gear`, `.vtol`, `.is_landed`. Gear and VTOL are `DEPLOYED` or `RETRACTED`, and `DEPLOYING` or `RETRACTING` while moving; all four were seen on LIVE. The gear took about 4 s to move, VTOL about 3 s.
- Instruments: `vehicle.state.flight.instruments.speed` (0 to 388 seen), `.altitude`, `.radar_altitude`, `.heading` (0 to 360), `.vertical_speed_indicator`, `.atmospheric_density` (0.00005 to 1.2 seen), `.g_meter` (a `Gauge`: `current`, and `max` as the peak), `.hydrogen_fuel` (0.98 seen, a fraction of full), `.quantum_fuel`, and `.boost` (`engaged`, `output` and `reserves`, a fraction of full).
- IFCS settings, each an `Availability` of `enabled` and `active`, seen on LIVE: `ifcs_coupled`, `ifcs_esp`, `ifcs_gravity_compensation`, `ifcs_g_safe`, `ifcs_cruise_mode`, `ifcs_speed_limiter`, `ifcs_proximity_assist`, `ifcs_proximity_assist_landing`, `ifcs_stability`, `ifcs_core`, `ifcs_wind_compensation` and `ifcs_command_behaviour`. `ifcs_g_safe.active` went false while boosting and while the ship was powered down, and `ifcs_esp.active` while powered down. Whether `ifcs_coupled`, `ifcs_g_safe` and `ifcs_proximity_assist` follow their toggles was not tried (#33).
- IFCS flags, seen on LIVE: `advanced_hud_enabled_scm`, `advanced_hud_enabled_nav`, `course_prediction`, `ifcs_spacebreak_enables_boost`, `ifcs_g_safe_disabled_by_boost`. Others also saw `advanced_hud_labels` and `flight_light_amplification`.

**Weapons**, while seated: the gimbal lock (`weapons.settings.gimbals_locked`), each weapon's `name`, `is_powered`, `ready_to_fire` and `contained_in_preset` (`weapons.weapons[]`, six in the ship seen on LIVE), and the countermeasures with their `type` (`DECOY`, `NOISE`) and `amount` (`weapons.countermeasures[]`). The active group (`weapons.preset_index`, `.preset_name`) was not seen, so it was the first group.

**Events**: `events.events[].type`. The definitions name the events spawn, death, entering a seat, leaving a seat, respawn and being downed. Seen on LIVE: entering and leaving a seat, each in one frame only, so an event is lost with the frame it was in.

**Added in the 5.0 definitions**, not yet seen in a stream:

- Quantum travel: `vehicle.state.quantum_travel.state` (off, idle, aligning, traveling, cooldown), `.spool_ratio`, `.calibration_ratio`, `.destination`, `.eta_seconds`, `.remaining_distance_m`.
- The player: `actor.operator_mode` (flight, combat, turret, missile, scanning, mining, quantum navigation, refuel, salvage), `actor.crime_stat`, `actor.player_name`, and the tracked contract (`actor.tracked_contract`: its title, giver, current objective, objectives done and total, end time).
- The game: `game.state`, `game.menu_open`, `game.game_mode`, and `game.debug`, with the frame rate and frame times, the GPU time, video memory, the network's ping and loss, the server's frame rate and the shard.

**Quirks seen**:

- In space, altitude is `FLT_MAX` (about 3.4e38), meaning no altitude. Seen on LIVE: `altitude` read `FLT_MAX` for the whole session, landed too. `radar_altitude` read the height above the ground (0.08 landed), and `FLT_MAX` out of its range.
- Quantum fuel has read 0 so far: seen on LIVE too, as it was never sent.
- While the ship is still, G-load can read 0 and heading 360. Seen on LIVE: `g_meter.current` and `vertical_speed_indicator` went missing, that is 0, at rest.
- `external_temperature` read -273.15 at times on LIVE, absolute zero, which seems to mean no reading.
- A few fields flickered for one frame on LIVE: `crew_role` went missing for one frame just after entering the seat, `is_landed` for one frame at touchdown, and `ready_to_fire` for one frame in flight.
- A pressure drop while not in EVA is a sign of decompression.

## What the Stream Does Not Show

So these stay with `Game.log` or assumed state:

- The player's position or location. The 5.0 definitions add `actor.location` (`hierarchy[]`, `jurisdiction`, `armistice_zone`).
- Doors: the definitions, 4.10 LIVE's included, have `vehicle.state.doors` (`open_state`, `lock_state`). Seen on LIVE: it was never sent, though a door was opened and closed.
- Fuses, and individual components' damage.
- Other players, targets, and what other crew members do. Only its effect on the ship shows.
- The ship while the player is on foot.
- The game's phase before the player is loaded in: the stream starts only then, and on LIVE the service did not answer before. The 5.0 definitions add `game.state` (front end, loading, in game) and `game.menu_open`, so a 5.0 stream may start earlier.

## What the App Takes From It

The signals and readings the stream feeds. The layer that holds them is in `docs/game.md` "The Game-State Layer". The code is `TelemetrySignals` and `TelemetryReadings`, each reading a frame with the running build's schema, from the path of each field. Each field is resolved by name once, so that a field the build lacks is never claimed. Both hold no state, so that any thread may decode with them.

### Signals

| Signal | Field | States |
|---|---|---|
| `landing_gear` | `vehicle.state.flight.state.gear` | `DEPLOYED` `down`, `RETRACTED` `up`, `DEPLOYING` `deploying`, `RETRACTING` `retracting` |
| `vtol` | `vehicle.state.flight.state.vtol` | `DEPLOYED` `on`, `RETRACTED` `off`, `DEPLOYING` `deploying`, `RETRACTING` `retracting` |
| `power` | `vehicle.state.power.powerplants` | set `on`, missing `off` |
| `power_shields` | `vehicle.state.power.shield_generators` | set `on`, missing `off` |
| `power_thrusters` | `vehicle.state.power.engines` | set `on`, missing `off`; once confirmed (#33) |
| `power_weapons` | `vehicle.state.power.weapons` | set `on`, missing `off`; once confirmed (#33) |
| `lights` | `vehicle.state.lights_enabled` | set `on`, missing `off`; once confirmed (#33) |
| `gimbals` | `weapons.settings.gimbals_locked` | set `locked`, missing `unlocked`; once confirmed (#33) |
| `decoupled` | `vehicle.state.flight.settings.ifcs_coupled.active` | missing `on`, set `off`; once confirmed (#33) |
| `master_mode` | `vehicle.state.master_mode.mode`, 5.0 | navigation `nav`, SCM `scm` |
| `seat` | `actor.state.locomotion` | `ON_FOOT` `on_foot`, `SEATED` `seated` |
| `operator_mode` | `actor.operator_mode`, 5.0 | each mode to the state of the same name: flight, combat `guns`, missile, turret, scanning `scan`, mining, quantum navigation `quantum`, refuel, salvage |
| `warning_<key>` | `vehicle.state.annunciators.<key>` | `OFF` `off`, `NOMINAL` `nominal`, `MINOR_ON` and `MINOR_FLASHING` `minor`, `MAJOR_ON` and `MAJOR_FLASHING` `major` |
| `breathable` | `actor.environment.breathable_atmosphere` | set `yes`, missing `no`; unknown with no `environment` part |

- **An enum's values** are named in the table by their names without the prefix the enum's names share, up to its last underscore: the definitions write `VEHICLE_COMPONENT_DEPLOYMENT_STATE_DEPLOYED` for `DEPLOYED`, and `ACTOR_OPERATOR_MODE_COMBAT` for combat. A value matches only the table's name that is its whole name after the prefix, never one it merely ends with, so that `MINOR_ON` is never taken for an `ON` and the table's order decides nothing. The facts drop the same prefix ("The Feed"). A missing enum is its first value, `…_UNSPECIFIED`, which the table does not name.
- **"Once confirmed"**: the field is in the stream, but it was not seen to follow its toggle on LIVE. Until #33 confirms it, the signal stays with assumed state, so that a field that does not follow its toggle never overrides an action sent.
- **A missing field** inside a part that is sent is its default ("What the Stream Holds"), so `power` is `off` when `powerplants` is missing from a `vehicle` part that is there.
- **A value the table does not name**, such as master mode's stealth or a value a patch adds, releases the signal, logged once, so that the other sources show it.
- **A field the build lacks** is never claimed: `master_mode` stays with assumed state on 4.10 LIVE.
- **The seat**: the ship's signals are claimed from the first frame with a `vehicle` part, about 6 s after the player sits down, so that assumed state shows them until then.
- **Leaving the seat**: in the frame the `vehicle` part goes, telemetry releases the ship's signals, and each signal with actions passes its last state to assumed state, with that frame's time. A moving state passes the state it moves to. The warnings, which no action sets, turn unknown. The next seat corrects every one of them.
- **The stream's end** releases every signal, as on leaving the seat. While the game is not running, every signal turns unknown instead.
- **`breathable`** is the player's, not the ship's: no action sets it, so it has no start state, and leaving the seat leaves it as it is. With no `environment` part it is unknown, and the stream's end makes it unknown, as for the warnings. The `environment` message counts as its part, not only `actor` (`OwnPart` in the table), so that an `actor` part sent without it never reads as `no`.

### Readings

| Reading | Field | Unit and step |
|---|---|---|
| `hydrogen_fuel` | `vehicle.state.flight.instruments.hydrogen_fuel` | fraction, 0.01 |
| `quantum_fuel` | `vehicle.state.flight.instruments.quantum_fuel` | fraction, 0.01 |
| `balance` | `actor.state.uec_balance` | aUEC, every change |
| `boost_reserves` | `vehicle.state.flight.instruments.boost.reserves` | fraction, 0.01 |
| `speed` | `vehicle.state.flight.instruments.speed` | m/s, 1 |
| `radar_altitude` | `vehicle.state.flight.instruments.radar_altitude` | m, 1 |
| `health`, `oxygen`, `hunger`, `thirst` | `actor.vitals.<name>`, `current` over `max` | fraction, 0.01 |
| `heart_rate` | `actor.vitals.heart_rate` | bpm, 1 |
| `decoys`, `noise` | `weapons.countermeasures[]`, `amount` of the item whose `type` is `DECOY` or `NOISE` | count, 1 |
| `hull`, 5.0 | `vehicle.state.health` | fraction, 0.01 |
| `shields`, 5.0 | `vehicle.state.shields.level` | fraction, 0.01 |
| `body_temperature` | `actor.vitals.body_temperature`, `current` alone | °C, 0.1 |
| `external_temperature` | `actor.environment.external_temperature` | °C, 1 |
| `crime_stat`, 5.0 | `actor.crime_stat` | level, 1 |

- **Three shapes**: a field is a number, a `Gauge` or a count. `TelemetryReadings` resolves each field into one case of the union `Shape(NumberField, GaugeField, CountField)`, each case holding only the slots of the frame's tree its shape needs ("The Feed"), and reads it with an exhaustive `switch`, so that a fourth shape is a compile error rather than read as one of the three. A `Gauge` is read as a ratio, or as its `current` alone (`ReadingShape.GaugeCurrent`), as for the body temperature.
- **The types**, read from the 4.10 LIVE and 5.0 PTU definitions: the instruments, `boost.reserves`, `vehicle.state.health`, `shields.level`, `heart_rate` and `external_temperature` are `float`s. Another vital is a `Gauge` of two `float`s, `current` and `max`, and the reading is `current` over `max`. A countermeasure is an item with an enum `type` and a `uint32` `amount`. `crime_stat` is read as any number type the build gives it; a build where it is not a number has no such reading.
- **Unknown** when the part it is in is not sent: the ship's and the weapons' readings on foot, so that a stale number never shows. `FLT_MAX` (any value of 1e38 or more) is unknown too, so `radar_altitude` out of its range is. For `external_temperature` the `environment` message counts as its part, as for `breathable`.
- **A missing field** inside a part that is sent is 0, as for the signals.
- **A `Gauge` with a `max` of 0** is unknown, not a division by 0. So is a vital whose `Gauge` is missing, which has no `max` either.
- **A countermeasure** is the `amount` of the last item of its type, and 0 while the weapons are sent with no item of that type, since a ship without that countermeasure has none.
- **A build without a field** has no such reading: `hull` and `shields` are in the 5.0 definitions only.
- **Published** by `ReadingGate`: a step or more from the value last published, at most 4 times a second (timed by the frames' times, so that no clock is needed), and at once when it turns known or unknown. A float that moved by one step counts as one, though it is a hair less in a double (0.51 less 0.50). The `balance` is published at every change, with no step and no limit of 4 a second, since the ledger keeps it whole (`docs/ledger.md` "An Entry").
- **`quantum_fuel`** was never sent on 4.10 LIVE, so it reads 0 while the ship is sent. The ledger leaves a fuel out until it has been above 0 since the player sat down (`docs/ledger-legs.md` "The Ship's Fuel").
- **`body_temperature`** is the `Gauge`'s `current` alone, in °C (36.5 seen on LIVE, out of a `max` of 100), since `current` over `max` means nothing for a temperature. It is unknown when the `Gauge` is missing or its `max` is 0, as another vital is.
- **`external_temperature`** at -273 or below is unknown, since the game sends -273.15 for no reading ("What the Stream Holds"). The table gives the floor per field (`NoReadingAtOrBelow`).
- **The views `player_now`, `ship_now` and `warnings_now`** are written from these and the readings and signals above (`docs/voice-llm-readings.md` "The Game's Readings as Views"), and take the whole state as unknown with no frame for 2 s, `TelemetryFeed.StalledAfter`, by `TelemetryFeed.LastFrame` (`docs/game.md` "The Game-State Layer").
- **Left out**: `altitude`, which read `FLT_MAX` throughout on LIVE; `heading`, the G-meter, the vertical speed, the pressure and the gravity, which nothing needs yet. A reading is added when something needs it.

## Actions

`ListTriggerableActions` gives the list for the running build. On 4.10 LIVE 4.10.201.48085 it answers `UNIMPLEMENTED`, with `server.game.telemetry.trigger.actions.enabled = 1` in `user.cfg`, so LIVE takes no actions. On the PTU in November 2026 it had 112 actions:

- **Lights and player**: `v_lights`, `v_lights_on`, `v_lights_off`, `mobiglas`, `toggle_flashlight`, `v_starmap`, `visor_wipe`.
- **Emotes** (34): `emote_` and agree, angry, atease, attention, blah, bored, bow, burp, cheer, chicken, clap, come, cry, dance, disagree, failure, flex, flirt, gasp, gloat, greet, laugh, launch, point, rude, salute, sit, sleep, smell, taunt, threaten, wait, wave, whistle.
- **Seat and operator modes**: `v_eject`, `v_emergency_exit`, `v_enter_remote_turret_1` to `_3`, `v_light_amplification_on`, `_off`, `_toggle`, `v_operator_mode_cycle_forward`, `_back`, and `v_set_` with `flight`, `guns`, `scan`, `quantum`, `mining`, `salvage`, `refuel` and `_mode`.
- **Ship**: `v_flightready`, `v_open_all_doors`, `v_close_all_doors`, `v_toggle_all_doors`, `v_lock_all_doors`, `v_unlock_all_doors`, `v_toggle_all_doorlocks`, `v_lock_all_ports`, `v_unlock_all_ports`, `v_toggle_all_portlocks`, `v_self_destruct`, `v_toggle_docking_request`.
- **Flight**: `v_atc_request`, `v_deploy_landing_system`, `v_retract_landing_system`, `v_toggle_landing_system`, `v_vtol_on`, `_off`, `_toggle`, `v_flight_advanced_hud_on`, `_off`, `_toggle`, `v_ifcs_gsafe_on`, `_off`, `v_ifcs_toggle_gforce_safety`, `v_ifcs_proximity_assist_on`, `_off`, `_toggle`, `v_ifcs_vector_decoupling_on`, `_off`, `_toggle`, `v_ifcs_toggle_esp`, `v_ifcs_reset_gmeter_max`, `v_master_mode_set_nav`, `v_master_mode_set_scm`, `v_master_mode_cycle`, `v_transform_deploy`, `v_transform_retract`, `v_transform_cycle`.
- **Power**: `v_power_set_on`, `_off`, `v_power_toggle`, and the same for `shields`, `thrusters` and `weapons` (`v_power_set_shields_on`, `v_power_toggle_shields` and so on).
- **Other**: `v_toggle_qdrive_engagement`, `v_target_hail`, and `v_invoke_ping`, the only action that can be held (`hold_ms`).

Most come as on and off as well as a toggle, so a caller can send the state it wants instead of a toggle.

**The game's answer** is in the reply's `status`. The gRPC call succeeds even when the game refuses:

| Status | Meaning |
|---|---|
| `OK` | Taken. For gear and VTOL the ship was seen to react; for the rest it means only that the game took it. |
| `FILTERED` | Taken but blocked now. Seen once, for `v_vtol_off`. |
| `MAP_INACTIVE` | The action's control group is not active: on-foot actions while seated, ship actions on foot. |
| `FAILED` | Tried and failed. Every door and port action failed in testing. |
| `UNKNOWN_ACTION`, `RATE_LIMITED`, `HOLD_NOT_ALLOWED` | In the 5.0 definitions, not yet seen. Their names suggest an action the build does not have, too many calls, and `hold_ms` on an action that can't be held. |

- Ship actions need a seat that controls the ship. Player actions need the player on foot.
- A refused action is not sent again as scan codes (ADR 0003).

`TelemetryClient` lists and runs the actions, writing an action's name as UTF-8 straight into the request's buffer and matching the answer's status as a span, so that a known status makes no string; `TelemetryActions` keeps the list for a game run, through which the input queue sends an action the service takes (`docs/bindings.md` "Sending"). The background app does not create either yet: it acts in the game only on the player's spoken command (`docs/brief.md` "Voice").

## The Definitions

The game packs its protobuf `FileDescriptorProto`s inside `StarCitizen.exe`, two files under `sc/game/telemetry/v1/`: `types.proto` with the frame's parts, and `api.proto` with the service, its requests and its responses. The app finds them (ADR 0004). The code is `DescriptorSearch` and `TelemetryDefinitions` in `src/Quartermaster.Game.Telemetry/`, with the wire reader and writer and the descriptor decoder in its `Protobuf/` folder. A field's type, `ProtoFieldType`, is named as `FieldDescriptorProto.Type` names it (`TypeDouble` for `TYPE_DOUBLE`), so that no public member is named after a .NET type, and `ProtoFieldTypes.Keyword` gives it as a `.proto` file writes it (`double`) for the commands to print.

The wire reader (`ProtoReader`) throws `InvalidDataException` at malformed input: a value that runs past the data, a field number of 0, a wire type protobuf lacks, an unbalanced group, and a varint longer than ten bytes or whose tenth byte is above 1, which would overflow 64 bits. So a corrupt frame is never read as a wrong number: it ends its stream as a fault ("The Connection").

1. **The search** reads the exe in 4 MB chunks, through a buffer rented from `ArrayPool<byte>`, so that it costs a buffer and not the exe's size in memory, and puts none on the large object heap. It looks for `sc/game/telemetry/v1/` preceded by the name field's tag (`0x0A`) and the name's length. A descriptor starts at that tag. The same name as a plain string, or as an import inside the other descriptor, has other bytes before it.
2. **The end**: a descriptor carries no length of its own. So the search reads the file's fields for as long as they are fields a `FileDescriptorProto` has, in ascending order as `protoc` writes them, and takes the longest run that decodes. Each candidate is read into one window of up to 1 MB, rented from `ArrayPool<byte>` once per search, so that a patch's many candidates don't each cost a new one; only the descriptor found is copied out. In both builds each descriptor ends with `syntax = "proto3"`, followed by zero bytes.
3. **The schema** is the decoded files: messages, enums and services by full name, and fields by name and by number. The decoder (`DescriptorDecoder`) keeps where each nested message, enum, service and file is in the input and decodes it from there, never copying its bytes; a type's name drops its leading `.` before it is decoded, and the syntax is compared as UTF-8. The app resolves each field it uses by name, as a dotted path from `TelemetryStreamResponse`, such as `vehicle.state.flight.state.gear`. A message or field the build lacks is missing, not an error, so that its signal falls back to the other sources (ADR 0003). An exe with no descriptors gives an empty schema, in which everything is missing. An enum with `allow_alias` names a number more than once: its first name is the one the app takes.
4. **The cache** is a `FileDescriptorSet` in the app's `cache` folder, one per channel: `telemetry-<channel>-<size>-<last-write ticks>.protoset`. A patch changes the exe's size or time, so the name misses and the exe is read again. The channel's older file is then deleted. It is written through a temporary file that is flushed to disk before it replaces the old one, as the settings and the ledger are, so that a power cut can't leave the move done and the bytes not yet written. A cache that does not decode is read past, with a warning, and so is one without the service, as an empty file is, so that the exe is read again rather than telemetry left off until the next patch. So an exe without the definitions is read at every start, which costs under 0.1 s. The load runs off the dispatcher (`LoadAsync`). The cache file is what `grpcurl -protoset` takes, for trying the service by hand.

**Checked** with the NativeAOT build:

| Build | Files | Messages, enums | Methods |
|---|---|---|---|
| 4.10 LIVE 4.10.201.48085 | `types.proto`, `api.proto` | 28, 9 | `TelemetryStream` |
| 5.0 PTU 5.0.202.46035 | `types.proto`, `api.proto` | 47, 14 | `TelemetryStream`, `TriggerGameAction`, `ListTriggerableActions` |

The search of either exe took under 30 ms with the exe in Windows' file cache, as it is right after the launcher patched it, and a first start after a patch costs under 0.1 s. Reading the cache takes about 5 ms.

## Watching the Stream

Two commands of the executable are for the developer. They write to the console, never to the app's log. The code is `SchemaCommand`, `WatchCommand`, `FrameFields` and `FrameTally` in `src/Quartermaster/ConsoleCommands/Telemetry/`, with the root command in `AppCommands` (ADR 0007). `Quartermaster.exe --help` lists the commands, and `--help` after a command gives its usage:

```text
Quartermaster telemetry-schema [<folder>] [options]
Quartermaster telemetry-watch [<folder>] [options]
```

- `telemetry-schema [--fields] [<folder>]` reads the definitions, from the cache or the exe, and prints the files, the service, its methods and how long the load took. `--fields` also prints every message and enum. It exits 0 when the service was found, 1 when not, 2 for wrong arguments or no game.
- `telemetry-watch [--seconds <N>] [--port <N>] [--strings] [<folder>]` connects to the running game, lists the actions the service takes and reads the stream until the game stops, the seconds pass or Ctrl+C. While it runs it prints each enum, flag and part of a frame that appeared, changed or went missing, with the time. At the end it prints the frame count and rate, and one line per field path: its type, in how many frames it was present, how often it changed and the values it took (a number's range). It exits 0 when frames were read, 1 when none were, 2 for wrong arguments, no game or definitions without a stream.
- The folder is the game's channel folder, its `Bin64` folder or its `StarCitizen.exe`. With none, both take the running game's, then the setting's, then LIVE in the default install folder (`docs/game.md` "The Folder and the Channel"). With one, they take it as the override does.
- Wrong arguments print the library's error and the command's help. The app turns the library's exit code 1 for them into 2, so that 1 stays a failed result. A token that starts with a dash is never taken as the folder, and `--seconds` and `--port` take digits only, `--port` up to 65535.
- Ctrl+C is left to `telemetry-watch` and not handled by the library, so that the command stops the stream and prints its summary however long that takes.
- `FrameFields` reads every value of a frame with the schema, as a dotted path with its type. A field the schema lacks shows as `#<number>`, so that a field a build adds shows.
- `--strings` shows the values of text fields, which may be personal data. Without it only their count is shown.
- `--record <file>` also writes a capture ("Recording a Session").

What a command prints holds the player's data (see below). To keep it, the player redirects the console to a file they name, outside the repo.

## Recording a Session

So that the ledger's design can be done from real play without a Claude session reading the raw recording, the player records a session and summarises it. The summary is what the design reads.

1. **Switch telemetry on** ("Switching It On"), and start the game.
2. **Record**: `Quartermaster telemetry-watch --record <capture file> <game folder>`, before or while playing, ending with the game's stop or Ctrl+C. The file must be new, so that none of the player's files is overwritten. The game's own `Game.log` needs nothing: it is copied out of the channel's folder after the session, before the next start moves it to `logbackups`.
3. **Summarise**: `Quartermaster summarise-session --telemetry <capture file> --log <Game.log copy> [--output <new file>]`. Either input may be left out. Without `--output` it writes to the console. It exits 0 when it wrote, 1 when a file can't be read or holds nothing to summarise, and 2 for no input named or an output that exists.

The capture (`Capture`, `CaptureWriter` and `CaptureContent` in `src/Quartermaster.Game.Telemetry/`) is text: a header, the start time in UTC, then one tab-separated line a change: seconds since the start, the path, and its value, which is left out for a path that went missing. It keeps every enum, flag and part (not a repeated item's part) that changed, the numbers `actor.state.uec_balance`, `…instruments.hydrogen_fuel` and `…instruments.quantum_fuel`, and the text `vehicle.state.class_name`. It also keeps the numbers of the vitals (`actor.vitals.health`, `.oxygen`, `.hunger` and `.thirst`, each `current` and `max`, `.body_temperature.current` and `.heart_rate`), `actor.environment.external_temperature`, and on 5.0 `vehicle.state.health` and `vehicle.state.shields.level` (`Capture.VitalPaths`), so that `player_status`'s bands are set from a recorded session (`docs/voice-llm-readings.md` "The Bands"). It keeps nothing else, so that no name or instance ID is written. Hunger and thirst change in almost every frame, so a capture grows by a line for each of them about 17 times a second.

## Summarising a Session

The code is in `src/Quartermaster/Recordings/`, apart from the ledger, which knows no source: `SessionSummary` builds the timeline, `Vitals` follows the vitals and the surroundings, `LogLineDescriber` describes a `Game.log` line, and `Placeholders` numbers the stand-ins. It is built on `GameLogParser` for the log's kinds, and reads `Game.log` as the app does, through `GameLogReader`, its last line too, so that each line is a span and only its description a string; a line that is empty, longer than the reader keeps or not valid UTF-8 is not counted. Times are since the session started, the first join of a server, else the first thing recorded; before it they are negative.

- **Phases** from the log: loading, menu and in game, each with its start and length.
- **Each change of the balance**, as its signed amount, never the balance. The first value seen is no change, and nor is the first after a missing one, which clears what the next is compared with. With it: seated or on foot, the ship's class, the armistice and monitored-space state from the log (unknown until the log announces one), the fuels, and the capture's other fields that changed within 2 s either side, to 12. Those fields leave out the capture's numbers, since the fuels are shown apart and the vitals change in almost every frame.
- **The ship's fuel**, hydrogen and quantum, as a fraction of the tank, at each zone change and quantum arrival from the log, at the start and end of quantum travel (`vehicle.state.quantum_travel.state`, 5.0), around each balance change, and when a tenth of the tank is crossed. A missing value is 0 while a ship is there, and unknown otherwise.
- **The log's events** by kind, in the log's wording where it holds no value. Every identifier, name, address and free-text value is a placeholder: `<address-1>`, `<port-1>`, `<shard-1>`, `<location-1>` (a spawn place, a destination, a location ID), `<vehicle-1>`, `<ship-1>` and `<player-1>`. One value gets one number, so that repeats can be told apart. A line whose values can't be found is its kind alone.
- **A line of no known kind** is only counted, never listed. Lines without a time are counted too.
- **No `<faction-N>` yet**: the log has no contract line parsed, so there is no faction to replace. It comes with the parser for contract lines (#41).
- **The ship's class** is shown as the game names it, since a class is a model and not a name the player chose. The ship's instance name is never recorded.
- **The vitals and the surroundings** (`Vitals`): health, oxygen, hunger and thirst as shares of their gauge, the body temperature, the heart rate, the outside temperature, and on 5.0 the hull and the shields. A section gives each one's least and most over the session, each with its time and seated or on foot, or "not recorded". The timeline gives the moments each crossed a step, with seated or on foot: a share at each tenth, the heart rate at each 10 bpm, the body temperature at each 0.5 °C, and the outside temperature at each 10 °C.
  - **A crossing counts** once the value is a quarter of a step past the edge, so that a value that hovers at an edge, as the heart rate does, is not listed at every frame. A value that returns from unknown crosses nothing.
  - **Read at each moment**: a gauge's `current` and `max` sent at the same time are read together, so that a new max never shows a false crossing.
  - **Missing**: a number missing inside a part that is sent is 0, as protobuf leaves out a default, and unknown while its part, or a part above it, is not sent, as the hull is on foot.
  - **No reading**: the outside temperature at -273 °C or below is shown as "no reading", in the timeline when it starts and when a reading comes again, and is left out of the least and most.

The summary is written to the file the player names and nowhere else. It is still the player's data, since its times are the times of play, so it stays out of the repo until the developer has read it.

## Personal Data

A frame holds the player's aUEC balance and their ship's instance ID, and the crew role and seat. In the 5.0 definitions it also holds the player's name, location, crime stat, tracked contract and shard. So, as with `Game.log` (`docs/brief.md` "Personal Data"):

- The app never writes a frame or a field's value to its own log.
- `telemetry-watch` prints values to the console only, and keeps nothing. A file it is redirected to is the player's and stays outside the repo.
- Tests use made-up frames, never ones recorded from a real session.
- The vitals are health data (`docs/security/player-data.md` "What Leaves the PC"), though they are the character's. A capture keeps them, and stays the player's, as it does for the balance. The summary's vitals describe the character's play, with no name or identifier, so a Claude session may read them to set the bands, as it reads the rest of the summary.
- No recording is committed: not the console's output, and not a capture, which holds the balance. A capture is never sent to an outside service. The summary of a session ("Summarising a Session") holds no balance, identifier, name or address, so a Claude session may read it, but it is not committed either.
