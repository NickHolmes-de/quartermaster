# The Game

How the app finds the game's folder and channel, and what its game-state layer holds. The decisions are ADR 0005 (the game found from its running process) and ADR 0003 (the telemetry first, through one game-state layer). The code is in `src/Quartermaster/Game/` and `src/Quartermaster/GameState/`.

Finding the running game, its start and stop, is not yet written here: it is rewritten for this app, which watches the process itself.

## Reading the Process

The check never touches the game's memory (ADR 0005), so that Easy Anti-Cheat has nothing to object to:

- `Process.GetProcessesByName` lists the processes from the system's snapshot, which opens no handle to any of them.
- `OpenProcess` asks only for `PROCESS_QUERY_LIMITED_INFORMATION`. On that handle, `QueryFullProcessImageName` gives the path and `GetProcessTimes` the start time. The calls are source-generated with `LibraryImport`, so that they need no reflection under NativeAOT.
- When Windows refuses the handle, the game still counts as running and its path is unknown.

## The Folder and the Channel

The game runs from `<install>\StarCitizen\<channel>\Bin64\StarCitizen.exe`. The channel's folder, `<install>\StarCitizen\<channel>`, holds `Game.log`, `Data.p4k` and the player's `user` folder, so it is the folder the other parts take.

- **`GameInstall`** is the folder and the channel. The channel is the folder's name in capitals: `LIVE`, `PTU`, `EPTU`, `TECH-PREVIEW`.
- **From the running game's path** (`GameInstall.FromExecutable`): the executable must be `StarCitizen.exe` in a folder named `Bin64`, whose parent is the channel's folder. A path of another shape gives no folder.
- **From a setting** (`GameInstall.FromSetting`): a folder the developer sets, as an override for when Windows refuses the handle. It names the channel's folder, its `Bin64` folder, or the executable in it. Spaces around it and a trailing separator are ignored. One that names none of these gives no folder.

## The Game-State Layer

One layer holds what the app knows of the game, whichever source it came from (ADR 0003).

- **A signal** (`Signal`) is a named piece of state, such as `landing_gear`: the states it can take, its state at the game's start, the state counted as on, and the moving states it passes through. `GameSignals` lists them, written by hand, with the actions that change them.
- **A reading** (`Reading`) is a number, such as the fuel or the speed, with its unit and the smallest change that counts. It has no states and no assumed state. `GameReadings` lists them, and `TelemetryReadings.Table` gives the field each comes from.
- **Sources have a trust** (`SignalSource`), from least to most: assumed (what the actions sent imply), the game (its process and `Game.log`), and telemetry. The shown value is the most trusted one that is set, so that a less trusted source never replaces a more trusted one. Only telemetry sets a reading.
- **`GameStateLayer`** is called only on the dispatcher, so that it needs no lock. It tells each subscriber of a change, logs and goes on past a subscriber that throws, and says whether anything subscribes to a signal or reading, so that a part runs only while it is needed.
- **`AssumedState`** is the least trusted source: the state the actions sent imply, from `GameSignals.Effects`. A toggle of a signal that is unknown leaves it unknown. A wrong effect list is found at the start.
- **`game_status`** has the states `not_running` and `running`, and the phases `loading`, `menu` and `in_game` that `Game.log` gives. `GameSignals.IsRunning` says whether a state means the process runs.
- **At the game's start** every other signal goes to its start state, and **at its stop** to unknown. A new ship or a respawn resets the signals in `GameSignals.ShipSignals`.

## Telemetry

The game's local telemetry service is read with the code in `Game/Telemetry/` (ADR 0004):

- **`TelemetryDefinitions`** reads the service's schema out of the game's executable with `DescriptorSearch`, and caches it per channel, named with the executable's size and last-write time, so that the executable is read again only after a patch. Without a schema, the signals fall back to the other sources.
- **`TelemetryClient`** calls the service: the list of actions, the stream of frames, and `TriggerGameAction`. A response is decoded by the field names of the schema, so that a renumbered field still reads.
- **`TelemetryReadings`** reads the readings a frame feeds, with the running build's schema, from the path of each field.

## Pressing an Action

`Press` says how a game action is pressed, from the game's activation modes: a tap, a double-tap, a hold, or a hold for a set time. `PressTimings` holds the times. Sending the keys is not carried over in this phase.
