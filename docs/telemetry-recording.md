# Recording the Stream

The part of the game's telemetry (`docs/telemetry.md`) on the developer's commands that watch the stream, and on recording a session and summarising it without personal data.

## Watching the Stream

Two commands of the executable are for the developer. They write to the console, never to the app's log. The code is `SchemaCommand`, `WatchCommand`, `FrameFields` and `FrameTally` in `src/Backend/Mags/ConsoleCommands/Telemetry/`, with the root command in `AppCommands` (`docs/app-commands.md`). `Mags.exe --help` lists the commands, and `--help` after a command gives its usage:

```text
Mags telemetry-schema [<folder>] [options]
Mags telemetry-watch [<folder>] [options]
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

1. **Switch telemetry on** ("Switching It On" in `docs/telemetry.md`), and start the game.
2. **Record**: `Mags telemetry-watch --record <capture file> <game folder>`, before or while playing, ending with the game's stop or Ctrl+C. The file must be new, so that none of the player's files is overwritten. The game's own `Game.log` needs nothing: it is copied out of the channel's folder after the session, before the next start moves it to `logbackups`.
3. **Summarise**: `Mags summarise-session --telemetry <capture file> --log <Game.log copy> [--output <new file>]`. Either input may be left out. Without `--output` it writes to the console. It exits 0 when it wrote, 1 when a file can't be read or holds nothing to summarise, and 2 for no input named or an output that exists.

The capture (`Capture`, `CaptureWriter` and `CaptureContent` in `src/Backend/Mags.Game.Telemetry/`) is text: a header, `# mags telemetry capture 1` (a capture recorded before the app was renamed has `# quartermaster telemetry capture 1`, which is read the same), the start time in UTC, then one tab-separated line a change: seconds since the start, the path, and its value, which is left out for a path that went missing. It keeps every enum, flag and part (not a repeated item's part) that changed, the numbers `actor.state.uec_balance`, `…instruments.hydrogen_fuel` and `…instruments.quantum_fuel`, and the text `vehicle.state.class_name`. It also keeps the numbers of the vitals (`actor.vitals.health`, `.oxygen`, `.hunger` and `.thirst`, each `current` and `max`, `.body_temperature.current` and `.heart_rate`), `actor.environment.external_temperature`, and on 5.0 `vehicle.state.health` and `vehicle.state.shields.level` (`Capture.VitalPaths`), so that `player_status`'s bands are set from a recorded session (`docs/voice-llm-readings.md` "The Bands"). It keeps nothing else, so that no name or instance ID is written. Hunger and thirst change in almost every frame, so a capture grows by a line for each of them about 17 times a second.

## Summarising a Session

The code is in `src/Backend/Mags/Recordings/`, apart from the ledger, which knows no source: `SessionSummary` builds the timeline, `Vitals` follows the vitals and the surroundings, `LogLineDescriber` describes a `Game.log` line, and `Placeholders` numbers the stand-ins. It is built on `GameLogParser` for the log's kinds, and reads `Game.log` as the app does, through `GameLogReader`, its last line too, so that each line is a span and only its description a string; a line that is empty, longer than the reader keeps or not valid UTF-8 is not counted. Times are since the session started, the first join of a server, else the first thing recorded; before it they are negative.

- **Phases** from the log: loading, menu and in game, each with its start and length.
- **Each change of the balance**, as its signed amount, never the balance. The first value seen is no change, and nor is the first after a missing one, which clears what the next is compared with. With it: seated or on foot, the ship's class, the armistice and monitored-space state from the log (unknown until the log announces one), the fuels, and the capture's other fields that changed within 2 s either side, to 12. Those fields leave out the capture's numbers, since the fuels are shown apart and the vitals change in almost every frame.
- **The ship's fuel**, hydrogen and quantum, as a fraction of the tank, at each zone change and quantum arrival from the log, at the start and end of quantum travel (`vehicle.state.quantum_travel.state`, 5.0), around each balance change, and when a tenth of the tank is crossed. A missing value is 0 while a ship is there, and unknown otherwise.
- **The log's events** by kind, in the log's wording where it holds no value. Every identifier, name, address and free-text value is a placeholder: `<address-1>`, `<port-1>`, `<shard-1>`, `<location-1>` (a spawn place, a destination, a location ID), `<vehicle-1>`, `<ship-1>` and `<player-1>`, and for the contract lines `<contract-1>` (a contract's ID), `<definition-1>` (its definition, which names its giver) and `<definition-id-1>` (the definition's ID). One value gets one number, so that repeats can be told apart. A line whose values can't be found is its kind alone.
- **The contract lines**: an accept as `contract accepted` with its contract, never its title; an end as `contract ended` with its contract and its kind (`completed`, `failed`, `abandoned` or `ended`); and an objective's marker as `objective marked` with its contract, definition and definition's ID. Each value is the one the parser read, so that a value it drops has no placeholder and the lines of one contract pair as they do in the app.
- **A purchase, a blueprint and a claim**: a purchase confirmed as `purchase confirmed` with its shop and item as placeholders and its quantity and client price as numbers, so that the price can be set beside the balance's change; a blueprint as `blueprint received` with its item as a placeholder; and a claim as `claim confirmed`. A request is paired with its answer as in the app, and counted among the events with no line of its own.
- **A ship destroyed, the crime stat and the wounds**: the player's own ship as `own ship lost` and the player's kill as `ship destroyed by the player`, each with its class as the game names it, as below, and its reason, and never its owner, driver or killer; any other ship's line is counted and not listed. The crime stat raised, bleeding and incapacitated as `crime stat raised`, `bleeding` and `incapacitated`, with nothing of their text.
- **A line of no known kind** is only counted, never listed. Lines without a time are counted too.
- **The ship's class** is shown as the game names it, since a class is a model and not a name the player chose. The ship's instance name is never recorded.
- **The vitals and the surroundings** (`Vitals`): health, oxygen, hunger and thirst as shares of their gauge, the body temperature, the heart rate, the outside temperature, and on 5.0 the hull and the shields. A section gives each one's least and most over the session, each with its time and seated or on foot, or "not recorded". The timeline gives the moments each crossed a step, with seated or on foot: a share at each tenth, the heart rate at each 10 bpm, the body temperature at each 0.5 °C, and the outside temperature at each 10 °C.
  - **A crossing counts** once the value is a quarter of a step past the edge, so that a value that hovers at an edge, as the heart rate does, is not listed at every frame. A value that returns from unknown crosses nothing.
  - **Read at each moment**: a gauge's `current` and `max` sent at the same time are read together, so that a new max never shows a false crossing.
  - **Missing**: a number missing inside a part that is sent is 0, as protobuf leaves out a default, and unknown while its part, or a part above it, is not sent, as the hull is on foot.
  - **No reading**: the outside temperature at -273 °C or below is shown as "no reading", in the timeline when it starts and when a reading comes again, and is left out of the least and most.

The summary is written to the file the player names and nowhere else. It is still the player's data, since its times are the times of play, so it stays out of the repo until the developer has read it.
