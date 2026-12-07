# The Game

How the app finds the game's folder and channel, and what its game-state layer holds. The decisions are ADR 0005 (the game found from its running process) and ADR 0003 (the telemetry first, through one game-state layer). The code that finds the game, the game-state layer, and the bindings and input code are in `src/Backend/Quartermaster.Core/` (`Game/` and `GameState/`), the telemetry that feeds it in `src/Backend/Quartermaster.Game.Telemetry/`, and `Game.log`'s code in `src/Backend/Quartermaster.Game.GameLog/` (`docs/app-wiring.md` "The Projects").

## Finding the Running Game

`GameDetection` learns when the game starts and stops by watching for its process (ADR 0005). It runs on the dispatcher, through a job of the scheduler.

- **Checking**: once `Start()` is called, the job runs at once and then every 5 seconds (`GameDetection.CheckInterval`), so that a game that runs already is found. It asks `IGameProcess.Find()` for the process, which only reads the process list. Nothing else runs while the game is absent (`docs/brief.md` "Runs on Its Own").
- **When the process appears**: it reads the install from the process's path (`GameInstall.FromExecutable`), sets `IsRunning` and `StartedAt` (the process's start time, or the time the app noticed it), starts the game in the game-state layer, publishes `game_status` as `running` and raises `Changed`.
- **When the process is gone**: it stops the game in the layer, publishes `not_running` and raises `Changed`.
- **A relaunch**: each check compares the process's start time with `StartedAt`. A process that started later is a new run, as when the game crashed and was started again within one interval, so the process was never seen absent. It is a stop followed by a start, each raising `Changed`, so that the recorder ends the old session before the new one begins. A process whose start time is unknown is never taken for a relaunch.
- **`Install`** is the running game's folder and channel. It stays as the last one seen after the stop, and when the path cannot be read, so that the parts that need the folder work between runs. It is null until a path has been read. It is held in memory only, until the app has settings.
- **`IGameProcess`** has one member, `Find()`, so that a test drives the detection with a fake. `WindowsGameProcess` is the real one.

## Reading the Process

The check never touches the game's memory (ADR 0005), so that Easy Anti-Cheat has nothing to object to:

- `Process.GetProcessesByName` lists the processes from the system's snapshot, which opens no handle to any of them.
- `OpenProcess` asks only for `PROCESS_QUERY_LIMITED_INFORMATION`. On that handle, `QueryFullProcessImageName` gives the path and `GetProcessTimes` the start time. The calls are source-generated with `LibraryImport`, so that they need no reflection under NativeAOT.
- **The path is read only at a process's start**: a check that finds the process it found last, by its id and start time, gives the path read then, so that the check every 5 s makes no path. The path's buffer starts at 1024 characters on the stack. When `QueryFullProcessImageName` fails with `ERROR_INSUFFICIENT_BUFFER`, a rented buffer twice as long is tried, and so on up to Windows' longest path of 32,768 characters, so that a long install path still finds the game. Only the path found is made a string.
- **The path is taken apart as spans** (`GameInstall.FromExecutable`), so that only the folder and the channel are made strings. A folder written with `/` or with a doubled `\`, as a setting may be, is written in Windows' form, as `Path.GetDirectoryName` writes it.
- When Windows refuses the handle, or the path can't be read, the game still counts as running and its path is unknown. The app's log has the call and its error's code, never the path (DATA-6), once until the code changes or a read succeeds, since the check runs every 5 s.

## The Folder and the Channel

The game runs from `<install>\StarCitizen\<channel>\Bin64\StarCitizen.exe`. The channel's folder, `<install>\StarCitizen\<channel>`, holds `Game.log`, `Data.p4k` and the player's `user` folder, so it is the folder the other parts take.

- **`GameInstall`** is the folder and the channel. The channel is the folder's name in capitals: `LIVE`, `PTU`, `EPTU`, `TECH-PREVIEW`.
- **From the running game's path** (`GameInstall.FromExecutable`): the executable must be `StarCitizen.exe` in a folder named `Bin64`, whose parent is the channel's folder. A path of another shape gives no folder.
- **From a setting** (`GameInstall.FromSetting`): a folder the developer sets, as an override for when Windows refuses the handle. It names the channel's folder, its `Bin64` folder, or the executable in it. Spaces around it and a trailing separator are ignored. One that names none of these gives no folder.
- **One order** (`GameFolders` in `App`), for the background app and every command: the folder given (a command's `--game-folder` or folder argument), then the running game's, then the setting's, then LIVE in the default install folder (`GameFolders.Default`), so that a refused path falls back to the setting everywhere.
  - **`GameFolders.Find`** takes the whole order: `game-data update` and `game-data status`, `telemetry-schema` and `telemetry-watch`, the tray's "Update game data", and the channel whose universe's file the app loads.
  - **`GameFolders.WhileRunning`** is the running game's folder while it runs, its process's or else the setting's, and null while it is absent, never the default, which is a guess that could read another channel's files: the background app's `Game.log` and telemetry, and the bindings of `voice check`, `voice pick`, `voice mute-key` and `send`, which take the player's bindings while the game runs and the defaults while it does not.
  - A command reaches both through `ConsoleSession` (`GameFolder` and `RunningGameFolder`), which reads the process and the settings for it.

## The Game-State Layer

One layer holds what the app knows of the game, whichever source it came from (ADR 0003).

- **A signal** (`Signal`) is a named piece of state, such as `landing_gear`: the states it can take, its state at the game's start, the state counted as on, and the moving states it passes through. `GameSignals` lists them, written by hand, with the actions that change them.
- **A reading** (`Reading`) is a number, such as the fuel or the speed, with its unit and the smallest change that counts. It has no states and no assumed state. `GameReadings` lists them, and `TelemetryReadings.Table` gives the field each comes from.
- **Each signal has a trust slot per source** (`SignalSource`), from least to most trusted: assumed (what the actions sent imply), the game (its process and `Game.log`), and telemetry. A slot is a trust, not an origin: a source that falls back to a start state, or hands its last state over, writes the assumed slot. The newest value is shown, the more trusted slot winning a tie, unless a source claims the signal: then its claimant's value is shown, so that a less trusted source never replaces a source that reports every change. Only telemetry sets a reading.
- **The layer keeps its rules**, so that a source cannot get them wrong:
  - `Forget(id, source)` clears only that source's slot, so that a source never needs to ask whether another claims the signal.
  - `ResetToStart(ids, asOf)` sets each signal to its start state in the assumed slot, or to unknown when it has none, and `ResetToUnknown(ids, asOf)` sets each to unknown. A signal a source claims is left to it, and one whose shown value is newer than `asOf` is left as it is, so that a press made after the event stays shown.
- **`GameStateLayer`** keeps its signals and readings in an `OrderedDictionary`, so that `Signals` and `Readings` give them in the order they were given, as the type promises rather than `Dictionary` happens to. It is called only on the dispatcher, so that it needs no lock. It tells each subscriber of a change, logs and goes on past a subscriber that throws, and says whether anything subscribes to a signal or reading, so that a part runs only while it is needed.
  - **A subscription's first call** is made at once. If it throws, the subscription is removed before the exception reaches the caller, so that none is left that can't be disposed.
  - **The order**: a change made while subscribers are being told, as by a subscriber that publishes, claims, releases, forgets or resets, waits until every subscriber has been told, and then runs, in the order made. So every subscriber sees a signal's values in the order they were shown. A waiting change that throws is logged, since its caller has gone on.
  - **The thread rule**: a debug build checks that no call comes from a second thread while another is in the layer, and throws if one does, so that a call from the wrong thread fails in tests rather than racing in play. The check is compiled out of a release build. It can't insist on one thread, because the layer is built on the main thread and the dispatcher's loop runs its items on whichever pool thread its await resumes on. It doesn't insist on the dispatcher either, since every caller posts to it and that check would tie the layer to the dispatcher and need exceptions for building and disposing the app (#101). That is revisited when the overlay adds a second front end that could call the layer from its own thread.
- **`AssumedState`** is the least trusted source: the state the actions sent imply, from `GameSignals.Effects`. A toggle of a signal that is unknown leaves it unknown. A wrong effect list is found at the start.
- **`game_status`** has the states `not_running` and `running`, and the phases `loading`, `menu` and `in_game` that `Game.log` gives. `GameSignals.IsRunning` says whether a state means the process runs. `GameDetection` and `Game.log` write it into one game slot. That is safe because the process claims the signal for that slot: the newest of the two is shown, a phase from the log while the game runs, and the process's `not_running` at its stop, which is newer than every line of the run.
- **State only**: the layer holds what the game is, not what it did. The ledger's events and named facts, such as a jump or the ship's class, reach the recorder through its own input and never through the layer (ADR 0010, `docs/ledger-recorder.md` "What the Recorder Takes From the Game"). The recorder's adapter still subscribes to the layer's balance and fuels, and passes them on as cases of that input. What the game shows now for the next trip, the ship, the stop and the target by name, is followed from that input too (`CurrentTrip`, `docs/ledger-measures.md` "The Fuel a Leg Usually Takes").
- **The state now has no holder of its own** (#349): the player's and the ship's state as it is now is read from this layer, with the ship, the seat, the landing and the fuels from `CurrentTrip`, by whoever needs it: voice's state note and the crew member's store, whose `now` tables are written from it before each query (`docs/voice-llm-readings.md` "The Game's Readings as Views"), and Phase 3's overlay for its derived readings. So voice keeps no copy of it beyond those tables, replaced at each query, and the overlay reads the same values. It is held only in memory, never written to disk or to the app's log. A reader asks on the dispatcher, as for any of the layer's values.
- **A stall shows only in the frames' times**: the layer holds a value unchanged while nothing moves, so it can't tell a quiet stream from one that stopped without ending. `TelemetryFeed.LastFrame` is the time of the last frame it decoded, by the feed's clock, readable from any thread and kept past the stream's end, and a reader takes the state as unknown with no frame for `TelemetryFeed.StalledAfter`, 2 s.
- **At the game's start** every other signal goes to its start state, and **at its stop** to unknown. A claimed signal keeps only its claimant's value at the stop, so that it turns unknown when the claimant releases it. A ship just called resets the signals in `GameSignals.ShipSignals` to their start states, and a respawn after a death resets them to unknown, both through the layer's reset.

## Telemetry

The game's local telemetry service is read with the code in `src/Backend/Quartermaster.Game.Telemetry/` (ADR 0004), a project of its own that references only `Quartermaster.Core` (`docs/app-wiring.md` "The Projects"), sorted into folders by job, each its own namespace under `Quartermaster.Game.Telemetry`:

- **The top folder** holds the connection's lifecycle: `TelemetryClient`, `TelemetryConnection`, `TelemetryRun`, `TelemetryPorts`, `TelemetryDefinitions` and `DescriptorSearch`. `Grpc/` and `Protobuf/` hold the wire beneath them. It also holds the capture's file format, `Capture` with `FieldKind`, so that `Recordings` reads a capture from the telemetry code and not from a command (`docs/telemetry-recording.md` "Recording a Session").
- **`Decoding/`** holds what reads each frame: `TelemetryFeed`, `FrameDecoders`, `FrameTree`, `TelemetrySignals`, `TelemetryReadings`, `TelemetryFacts`, `ReadingGate` and `UnrecognisedFields`. The three decoders register the field numbers they resolved from the schema in one **`FrameTree`**: a node per message on a path, from the part down, with the leaves read on it (`Varint`, `Scalar` of a given type, `Text`) and, for a count, a `Pick` from a repeated message's items. One walk of a frame fills its `FrameValues`, from which each decoder reads its slots (`docs/telemetry-stream.md` "The Feed"). `FrameDecoders` holds one schema's tree, decoders, gate and buffers, and decodes a frame into what changed. `TelemetryReadings` holds each reading's shape as a union, `Shape(NumberField, GaugeField, CountField)` (`docs/telemetry-signals.md` "Readings"). Each decoder's `Decode(frame)` walks a frame alone, for a caller that has one frame, such as a test.
- **`Layer/`** holds the glue into the game-state layer, `TelemetrySignalSource`. It takes a frame's signals as a dictionary by name, and its readings as their names with the changes by index (`ReadingChange`), and joins the two on the dispatcher, so that the feed's thread never makes a dictionary of readings.
- **`Setup/`** holds the check and the switch-on: `TelemetrySetup`, `UserConfig` and `UserEnvironment`.
- **No command is here**: the developer's `schema` and `watch` commands, with `FrameTally` and `FrameFields`, are console commands, in `src/Backend/Quartermaster/ConsoleCommands/Telemetry/`, so that nothing under `Game/` uses `System.CommandLine` or the console (ADR 0011).

The parts:

- **`TelemetryDefinitions`** reads the service's schema out of the game's executable with `DescriptorSearch`, and caches it per channel, named with the executable's size and last-write time, so that the executable is read again only after a patch. Without a schema, the signals fall back to the other sources.
- **`TelemetryClient`** calls the service: the list of actions, the stream of frames, and `TriggerGameAction`. A response is decoded by the field names of the schema, so that a renumbered field still reads.
- **`TelemetryReadings`** reads the readings a frame feeds, with the running build's schema, from the path of each field.
- **`TelemetryFacts`** reads what the signals and readings do not give, for the ledger's context: the movement state and crew role under the game's names, the ship's class, and whether it is landed and powered.
- **`TelemetryConnection`** runs the stream for one game run, on the ports `TelemetryPorts` gives, and tries again while no port answers. `TelemetryRun` starts and stops it, so that the stream is read only while something needs it.
- **`TelemetryFeed`** decodes each frame off the dispatcher, in one walk, with `TelemetrySignals`, `TelemetryReadings` and `TelemetryFacts`, lets a reading through `ReadingGate` only when it moved enough, and posts to the dispatcher only what changed. `TelemetrySignalSource` then publishes it into the layer as the telemetry source.
- **`TelemetrySetup`** checks whether the service is switched on (`user.cfg` and the user's environment variable) and adds what is missing on the player's command. It takes the folder from `GameDetection.Install`.

`docs/telemetry.md` has the service, `docs/telemetry-stream.md` what the stream holds, and `docs/telemetry-signals.md` what the app takes from it.

## `Game.log`

`src/Backend/Quartermaster.Game.GameLog/` tails `Game.log` in the channel's folder throughout each run of the game. `GameLogSource` publishes the game's phase, the zones and quantum travel into the layer as the game source, and resets the ship's signals when a ship is called or the player respawns. `docs/game-log-lines.md` and `docs/game-log-travel.md` have the lines it reads, and `docs/game-log.md` how it tails the file and what the log does not show.

## Pressing an Action

`Press` says how a game action is pressed, from the game's activation modes. It is a union, `Press(Tap, DoubleTap, Hold, HoldFor)`, so that only `HoldFor` has a hold time and a tap can't carry one. `PressTimings` holds the times. The bindings, and the input queue that sends an action through the telemetry service or as scan codes, are in `docs/bindings.md`.
