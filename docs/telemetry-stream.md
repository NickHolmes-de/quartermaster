# The Stream

The part of the game's telemetry (`docs/telemetry.md`) on its stream: how the feed decodes it, what it holds, and what it does not show.

## The Feed

`TelemetryFeed` decodes the stream's frames off the dispatcher and posts to it only what changed, so that 17 frames a second cost it nothing while nothing shown changes. The connection calls it from its own thread, and a lock keeps a run that is stopping apart from the next.

- **A frame's life**: the gRPC reader (`GrpcFrameReader`) reads each frame into one buffer it reuses, growing it to the longest frame, so that a frame costs no allocation. The connection hands the feed a `ReadOnlySpan<byte>` of that buffer, valid only during the call: the next read writes over it. The feed decodes the frame before it returns and posts only what it decoded, never the frame. A span can't be kept past the call, so no part can read a frame after the next read by mistake. The unary calls, the actions' list and an action's result, copy their response, since they keep it.
- **A new schema** (a new build or a new run) makes a new `FrameDecoders`: the tree of field numbers, the three decoders, the gate and the buffers they reuse, all built from that schema. So it forgets the last frame and what the gate published. They are built first and published with the schema together, so that no frame is decoded with a set half-built or built for the last schema. When one can't be built from the schema, the log says so once, by the exception's type (DATA-6), and the build's frames are skipped: its telemetry is degraded, and the other sources stand in (`docs/game.md` "The Game-State Layer").
- **One walk** (`FrameTree`): each decoder, as it is built, resolves its fields by name and registers their numbers in the schema's tree. The tree has a node for each message on a field's path, from the frame's root down, and on each node the leaves read there. A leaf is a varint, a number of a given type, or a text. Each frame is then walked once from its root, by the schema, so that each field's tag is read once. The walk enters every message the schema names, to count what it does not recognise, and keeps a leaf's value only where the tree holds one. The decoders then read their values from the walk's results (`FrameValues`), never from the frame.
  - **The last occurrence** of a message counts, as a protobuf reader takes it. Entering an occurrence of a node clears everything an earlier occurrence wrote under it, so that only the last stands. A leaf's last occurrence on its wire type is kept; one on another wire type is skipped.
  - **A part is sent** when its node was entered. A field missing inside a part that is sent reads as its default, as before.
  - **A count's items** (the countermeasures) form a node entered once per item. As an item ends, the count takes its `amount` if its `type` is the one asked for, so that the last item of that type stands, and 0 while none is.
  - **A text** is kept as where it lies in the frame, and is made a string only by the fact that reads it, before the feed returns.
  - **The results** are arrays the tree reuses, one per kind of leaf, so that a walk allocates nothing. So a tree is walked by one thread at a time: the feed walks it under its lock.
- **The signals** are decoded with `TelemetrySignals` into an array indexed like their resolved fields, and compared with the last frame's array. Only when a signal's state differs, and for the first frame, is a dictionary of the states made and posted.
- **The readings** are decoded with `TelemetryReadings` into an array indexed like their resolved fields, whose names `TelemetryReadings.Readings` gives in the same order. The `ReadingGate` is built per schema with that index. It writes each reading that changed enough ("Readings" in `docs/telemetry-signals.md`) into a buffer of `ReadingChange(Index, Value)` that is reused, and only when one did is a copy of them posted. `TelemetrySignalSource.ApplyReadings` takes the names with the changes, and joins each name to its value on the dispatcher.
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
