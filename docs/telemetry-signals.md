# What the App Takes From the Stream

The part of the game's telemetry (`docs/telemetry.md`) on what the app takes from the stream and gives it: the signals and readings, the actions, and the definitions they are read with.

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

- **An enum's values** are named in the table by their names without the prefix the enum's names share, up to its last underscore: the definitions write `VEHICLE_COMPONENT_DEPLOYMENT_STATE_DEPLOYED` for `DEPLOYED`, and `ACTOR_OPERATOR_MODE_COMBAT` for combat. A value matches only the table's name that is its whole name after the prefix, never one it merely ends with, so that `MINOR_ON` is never taken for an `ON` and the table's order decides nothing. The facts drop the same prefix ("The Feed" in `docs/telemetry-stream.md`). A missing enum is its first value, `…_UNSPECIFIED`, which the table does not name.
- **"Once confirmed"**: the field is in the stream, but it was not seen to follow its toggle on LIVE. Until #33 confirms it, the signal stays with assumed state, so that a field that does not follow its toggle never overrides an action sent.
- **A missing field** inside a part that is sent is its default ("What the Stream Holds" in `docs/telemetry-stream.md`), so `power` is `off` when `powerplants` is missing from a `vehicle` part that is there.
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

- **Three shapes**: a field is a number, a `Gauge` or a count. `TelemetryReadings` resolves each field into one case of the union `Shape(NumberField, GaugeField, CountField)`, each case holding only the slots of the frame's tree its shape needs ("The Feed" in `docs/telemetry-stream.md`), and reads it with an exhaustive `switch`, so that a fourth shape is a compile error rather than read as one of the three. A `Gauge` is read as a ratio, or as its `current` alone (`ReadingShape.GaugeCurrent`), as for the body temperature.
- **The types**, read from the 4.10 LIVE and 5.0 PTU definitions: the instruments, `boost.reserves`, `vehicle.state.health`, `shields.level`, `heart_rate` and `external_temperature` are `float`s. Another vital is a `Gauge` of two `float`s, `current` and `max`, and the reading is `current` over `max`. A countermeasure is an item with an enum `type` and a `uint32` `amount`. `crime_stat` is read as any number type the build gives it; a build where it is not a number has no such reading.
- **Unknown** when the part it is in is not sent: the ship's and the weapons' readings on foot, so that a stale number never shows. `FLT_MAX` (any value of 1e38 or more) is unknown too, so `radar_altitude` out of its range is. For `external_temperature` the `environment` message counts as its part, as for `breathable`.
- **A missing field** inside a part that is sent is 0, as for the signals.
- **A `Gauge` with a `max` of 0** is unknown, not a division by 0. So is a vital whose `Gauge` is missing, which has no `max` either.
- **A countermeasure** is the `amount` of the last item of its type, and 0 while the weapons are sent with no item of that type, since a ship without that countermeasure has none.
- **A build without a field** has no such reading: `hull` and `shields` are in the 5.0 definitions only.
- **Published** by `ReadingGate`: a step or more from the value last published, at most 4 times a second (timed by the frames' times, so that no clock is needed), and at once when it turns known or unknown. A float that moved by one step counts as one, though it is a hair less in a double (0.51 less 0.50). The `balance` is published at every change, with no step and no limit of 4 a second, since the ledger keeps it whole (`docs/ledger.md` "An Entry").
- **`quantum_fuel`** was never sent on 4.10 LIVE, so it reads 0 while the ship is sent. The ledger leaves a fuel out until it has been above 0 since the player sat down (`docs/ledger-legs.md` "The Ship's Fuel").
- **`body_temperature`** is the `Gauge`'s `current` alone, in °C (36.5 seen on LIVE, out of a `max` of 100), since `current` over `max` means nothing for a temperature. It is unknown when the `Gauge` is missing or its `max` is 0, as another vital is.
- **`external_temperature`** at -273 or below is unknown, since the game sends -273.15 for no reading ("What the Stream Holds" in `docs/telemetry-stream.md`). The table gives the floor per field (`NoReadingAtOrBelow`).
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
- A refused action is not sent again as scan codes (`docs/bindings.md` "Sending").

`TelemetryClient` lists and runs the actions, writing an action's name as UTF-8 straight into the request's buffer and matching the answer's status as a span, so that a known status makes no string; `TelemetryActions` keeps the list for a game run, through which the input queue sends an action the service takes (`docs/bindings.md` "Sending"). The background app does not create either yet: it acts in the game only on the player's spoken command (`docs/brief.md` "Voice").

## The Definitions

The game packs its protobuf `FileDescriptorProto`s inside `StarCitizen.exe`, two files under `sc/game/telemetry/v1/`: `types.proto` with the frame's parts, and `api.proto` with the service, its requests and its responses. The app finds them (ADR 0004). The code is `DescriptorSearch` and `TelemetryDefinitions` in `src/Backend/Mags.Game.Telemetry/`, with the wire reader and writer and the descriptor decoder in its `Protobuf/` folder. A field's type, `ProtoFieldType`, is named as `FieldDescriptorProto.Type` names it (`TypeDouble` for `TYPE_DOUBLE`), so that no public member is named after a .NET type, and `ProtoFieldTypes.Keyword` gives it as a `.proto` file writes it (`double`) for the commands to print.

The wire reader (`ProtoReader`) throws `InvalidDataException` at malformed input: a value that runs past the data, a field number of 0, a wire type protobuf lacks, an unbalanced group, and a varint longer than ten bytes or whose tenth byte is above 1, which would overflow 64 bits. So a corrupt frame is never read as a wrong number: it ends its stream as a fault ("The Connection" in `docs/telemetry.md`).

1. **The search** reads the exe in 4 MB chunks, through a buffer rented from `ArrayPool<byte>`, so that it costs a buffer and not the exe's size in memory, and puts none on the large object heap. It looks for `sc/game/telemetry/v1/` preceded by the name field's tag (`0x0A`) and the name's length. A descriptor starts at that tag. The same name as a plain string, or as an import inside the other descriptor, has other bytes before it.
2. **The end**: a descriptor carries no length of its own. So the search reads the file's fields for as long as they are fields a `FileDescriptorProto` has, in ascending order as `protoc` writes them, and takes the longest run that decodes. Each candidate is read into one window of up to 1 MB, rented from `ArrayPool<byte>` once per search, so that a patch's many candidates don't each cost a new one; only the descriptor found is copied out. In both builds each descriptor ends with `syntax = "proto3"`, followed by zero bytes.
3. **The schema** is the decoded files: messages, enums and services by full name, and fields by name and by number. The decoder (`DescriptorDecoder`) keeps where each nested message, enum, service and file is in the input and decodes it from there, never copying its bytes; a type's name drops its leading `.` before it is decoded, and the syntax is compared as UTF-8. The app resolves each field it uses by name, as a dotted path from `TelemetryStreamResponse`, such as `vehicle.state.flight.state.gear`. A message or field the build lacks is missing, not an error, so that its signal falls back to the other sources (`docs/game.md` "The Game-State Layer"). An exe with no descriptors gives an empty schema, in which everything is missing. An enum with `allow_alias` names a number more than once: its first name is the one the app takes.
4. **The cache** is a `FileDescriptorSet` in the app's `cache` folder, one per channel: `telemetry-<channel>-<size>-<last-write ticks>.protoset`. A patch changes the exe's size or time, so the name misses and the exe is read again. The channel's older file is then deleted. It is written through a temporary file that is flushed to disk before it replaces the old one, as the settings and the ledger are, so that a power cut can't leave the move done and the bytes not yet written. A cache that does not decode is read past, with a warning, and so is one without the service, as an empty file is, so that the exe is read again rather than telemetry left off until the next patch. So an exe without the definitions is read at every start, which costs under 0.1 s. The load runs off the dispatcher (`LoadAsync`). The cache file is what `grpcurl -protoset` takes, for trying the service by hand.

**Checked** with the NativeAOT build:

| Build | Files | Messages, enums | Methods |
|---|---|---|---|
| 4.10 LIVE 4.10.201.48085 | `types.proto`, `api.proto` | 28, 9 | `TelemetryStream` |
| 5.0 PTU 5.0.202.46035 | `types.proto`, `api.proto` | 47, 14 | `TelemetryStream`, `TriggerGameAction`, `ListTriggerableActions` |

The search of either exe took under 30 ms with the exe in Windows' file cache, as it is right after the launcher patched it, and a first start after a patch costs under 0.1 s. Reading the cache takes about 5 ms.
