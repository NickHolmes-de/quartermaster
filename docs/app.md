# The Background App

How the app runs on its own: one process with a tray icon, started with Windows, that waits for the game and records while it runs (`docs/brief.md` "Runs on Its Own"). It covers the process, its states, how its parts are wired, where its files live, how it shuts down, and the console commands that read what it records. The report is read in the console until the overlay's phase (ADR 0008). The code is in `src/Quartermaster/`, on the layers beneath it in the other projects ("The Projects"). The records themselves, what the recorder subscribes to and what it writes, are `docs/ledger.md`.

## One Executable, Two Faces

The one executable (ADR 0001) is both the background app and the console commands (ADR 0007). Running it with no command starts the background app. Running it with a command, such as `report`, runs that command and exits.

- **A console program** (`OutputType` `Exe`), so that a command typed in a terminal prints in that terminal and the shell waits for it to end.
- **Its manifest sets the console allocation policy to `detached`** (`consoleAllocationPolicy` in the application manifest), so that Windows gives it no console when it starts from Explorer or the Run key, and the background app shows no window. A command typed in a terminal still inherits that terminal's console.
- **This needs Windows 11 24H2** (build 26100) or later. Older Windows ignores the setting, and the background app then opens a console window that stays open while it runs (#39).
- **The manifest is embedded in the published executable**, with the icon the tray shows, through `ApplicationManifest` and `ApplicationIcon`, which NativeAOT carries into the native image. The publish (#13) checks both are there.
- **The speech-to-text's DLLs ship beside it**: `whisper.dll`, `ggml.dll`, `ggml-base.dll` and the `ggml-cpu-*.dll` variants of the pinned `whisper.cpp` release, which `scripts/publish.ps1` copies into the output (ADR 0013). They are loaded only when voice is switched on, after each passes its check (DEV-13, `docs/voice.md` "The Speech Model"), so that the app runs as one executable while voice is off.

## The Process

- **One instance.** At its start, the background app creates the named mutex `Local\Quartermaster.BackgroundApp`, before it opens its log, so that a second start never rotates the first one's log. If the mutex is already held, the second start exits with code 0 and does nothing else. `Local\` is the player's own session, and the ledger's file has its own guard (DATA-11, "The Ledger's File").
- **Started with Windows**, through the per-user Run key: the value `Quartermaster` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, holding the executable's full path in quotes.
  - The first start of the background app writes it, since the brief asks for the app to start with Windows, and the tray menu shows that it did.
  - The tray menu's "Start with Windows" turns it off and on. The choice is kept in the settings, so that a value the player turned off is never written again.
  - At each start with the choice on, a value that names another path, after the executable has moved, is written again with the current path.
  - Turning the app off in Windows' own Startup apps page is the player's choice too: the app never overrides it.
- **It keeps out of the game's way**: it sets its process to below-normal priority and asks Windows for EcoQoS (`SetProcessInformation` with `ProcessPowerThrottling`), so that it never competes with the game for a core. The working set and CPU are measured against the targets in #23.
- **Win32 is called through `LibraryImport`**, since WinForms and WPF are not AOT-compatible (ADR 0001): the mutex, the window and its message loop, the tray icon and its menu, the Run key and the process settings.

## The Tray Icon

The tray icon belongs to a hidden top-level window of the app's own, with its own thread and message loop (the UI thread). The window is top-level and not message-only, so that it receives `TaskbarCreated`, which tells it to add the icon again after Explorer restarts, and `WM_QUERYENDSESSION` and `WM_ENDSESSION`, which tell it Windows is shutting down ("Shutting Down").

- **The icon and its tooltip show the state** ("Its States"): waiting for the game, recording, with the game's channel (`LIVE`, `PTU`), or a problem, named, and voice's state on a second line (`docs/voice.md` "The App's States"). While voice is on and the store of places is missing, of an older format or from another build, a third line says so: "Places: not built yet", "Places: update needed" or "Places: update after the patch" (`docs/locations.md` "Knowing When to Update"). It is a note, not a problem. The tooltip holds no value from the game or the ledger. Until the app has an icon of its own (#40), the icon is the system's and only the tooltip shows the state.
- **A problem** is something the player can act on: the ledger can't be written, or telemetry is not switched on. It shows as the icon's problem face and its tooltip, and once as a notification, with no value in it.
- **The menu**, on a right click:
  - **Report**: opens the report in a terminal ("The Console Commands"): it starts the executable again with `report --keep-open` through the shell, which opens a console in the default terminal.
  - **Label entries**: opens `quartermaster label` in a terminal.
  - **Switch on telemetry**, shown only when the setup check finds it off: adds what is missing, on the player's click, never on the app's own (`docs/telemetry.md` "The Setup Check"). This appends to the channel's `user.cfg`, the one write into the game's folders that GAME-4 allows (#38).
  - **Voice**, with a check mark, **Callouts** and **Debriefs** under it, each with a check mark, **Pick push-to-talk buttons**, which opens `quartermaster voice pick private` in a terminal, and **Set up voice**, which opens `quartermaster setup` in one, so that a player who sees a missing model or "no speaking voice" on voice's line has one place to go (`docs/voice.md` "The App's States" and "Setting Voice Up").
  - **Update places**, shown only while the places' note shows: opens `quartermaster places update` in a terminal, with `--game-folder` and the folder the app knows (the running game's, or the setting's), or without it when the app knows none.
  - **Start with Windows**, with a check mark ("The Process"). A click writes the Run key first, then the settings. The check mark and the setting change only when both are written. If the Run key can't be changed, nothing changes. If the settings can't be written, the Run key is put back, so that the file and the key never disagree. Either failure is logged without the path or the key's value, and the menu offers the change again, since the tray has no way to say it.
  - **Open the data folder**: opens the app's folder in Explorer ("Where Its Files Live").
  - **Quit**: stops the app as "Shutting Down" says.
  - **The status lines**, greyed out, first in the menu, repeat the tooltip's lines: the app's state, voice's, and the places' note when there is one.
- **The UI thread changes no state.** A click posts its work to the dispatcher, and the dispatcher posts each change of the icon back to the UI thread, so that state stays on the dispatcher alone (`docs/game.md` "The Game-State Layer"). The tooltip's text is set from any thread and read on the UI thread, so it is `volatile`. A message that can't be posted to the window is logged with the last error's code.

## Its States

- **Idle**, while the game is not running: `GameDetection` checks for the game's process every 5 seconds, and nothing else runs (`docs/game.md` "Finding the Running Game"). The dispatcher, the scheduler and the UI thread each wait until something wakes them.
- **After the PC wakes from sleep**, the scheduler's wait ends on its own timer, and nothing makes the jobs due at once: no job waits longer than the detection's 5 seconds (`Game.log` and the recorder's confirmation run every second), so each runs within that of the wake.
- **Recording**, from the game's process appearing to its going: the telemetry stream is read, `Game.log` is tailed, and the recorder writes the ledger throughout. A session, from joining a server to leaving it, is the recorder's concern within this state (`docs/ledger.md`).
- **Stopping**, from Quit or the end of the Windows session to the process's exit ("Shutting Down"). Nothing new is read, and what was read is written.

A lost telemetry connection is no change of state: the connection is retried with a growing wait while the game runs (GAME-7), and the recorder notes the gap as `docs/ledger.md` says.

What the tray's tooltip shows of the state is `AppStatus`, the C# union `AppStatus(Idle, Recording, LedgerProblem)`, worked out by `BackgroundApp` at each change: a ledger that can't be written ("The Tray Icon") before the game running, before idle. Only `Recording` holds the game's channel, so that an idle status with a channel can't be made, and the tooltip's text is a switch over the cases, so that a new one is a compile error until it has a text.

## The Wiring

The background app's composition root, `BackgroundApp`, builds every part by hand and starts them in order. It does not run on the Generic Host (`Microsoft.Extensions.Hosting`): the app already has its own dispatcher and scheduler, which do what a hosted service would, and the host's packages (dependency injection, configuration, options and logging) would cost working set against the 30 MB target and handle console signals, not the window messages a tray app ends on. So the app keeps `AppLog` ("The App's Log"), as the developer decided on #35.

The parts, from input to the ledger:

1. **The dispatcher** (`Dispatcher`) runs every work item that touches state, one at a time, on its own loop. **The scheduler** (`Scheduler`) runs the timed jobs on it. **`AppShutdown`** starts both loops, owns the scheduler's cancellation and takes the shutdown's steps ("Shutting Down").
2. **The detection** (`GameDetection`) is a job of the scheduler. It raises `Changed` at the game's start and stop, and publishes `game_status` into the game-state layer.
3. **`Game.log`** (`GameLogSource`) is tailed by a job of the scheduler while the game runs, from `GameDetection.Install` and `StartedAt`. Its `Update` is called at each `Changed`.
4. **The telemetry** runs through `TelemetryRun`, `TelemetryConnection` and `TelemetryFeed` (`docs/telemetry.md` "The Connection", "The Run", "The Feed"). The connection reads frames off the dispatcher and the feed posts only what changed. `TelemetryRun.Update` is called at each `Changed`, and the stream runs while something subscribes, which the recorder's readings adapter does throughout the game's run.
5. **The game-state layer** (`GameStateLayer`) holds what is known of the game, from each source with its trust (`docs/game.md` "The Game-State Layer").
6. **The recorder** (`Recorder`) takes everything through its own input, `GameEvent`, one case at a time with `Take` (ADR 0010, `docs/ledger.md` "What the Recorder Takes From the Game"). The adapters of `LedgerInput` translate each source into a case: the detection at each `Changed`, each line of `Game.log` the recorder takes, each frame's facts from the feed, the connection's answer and the stream's end, and the layer's balance and fuels, which the adapter subscribes to. Each maps a source's type to a case and holds no ledger logic, so that a source that changes changes only its adapter. The recorder turns what changes into the ledger's records on the dispatcher, and keeps them in a queue. A job of the scheduler (`Ledger stops`, every second) confirms a stop and a refill once they have held, and is on only while one waits.
7. **The ledger's writer** appends the queued records after each batch of the dispatcher (the `afterBatch` of `Dispatcher.RunAsync`), all of a batch in one write, as "The Ledger's File" says. A record leaves the queue only once it is on the disk (DATA-8).

**The front ends call the app through `IAppCommands`**, which `BackgroundApp` implements: whether the app starts with Windows, turning that over, whether voice is on, turning it over, whether the store of places needs updating, opening its update, opening the data folder, the report, the labelling or the picking of the push-to-talk buttons, quitting, and the end of the Windows session. It names commands, not menu items, so that the overlay (Phase 3) calls the same interface as the tray. Each command posts its work to the dispatcher, so that a front end's own thread changes no state. The tray (`TrayWindow`, which implements `ITray`) is built before the app with nothing but the log, and is handed the commands when the app runs it (`ITray.Run(tooltip, commands)`), so that neither has to exist for the other to be built. A test drives the app through the commands a fake tray was handed.

Beside the parts, `BackgroundApp` opens Explorer and the console commands through **`Launcher`**, behind `ILauncher`, so that a test sees what would be started without starting it. `Launcher` builds each process's start info and hands it to the function it was given, the real `Process.Start` in the app.

**The store of places** is `PlacesStatus`: it loads the channel's store when voice is switched on (the running game's channel, else the setting's folder's, else LIVE) and forgets it when voice is switched off, reads it again when a `FileSystemWatcher` on `places\` sees it change and at each game start, and compares it with the build each new `Game.log`'s first line names. It works out the tray's note, and logs which builds differ, or that there is no store, once each time that changes, naming no place. The menu reads whether to offer "Update places" from a `volatile` flag the dispatcher sets.

**Voice** is `PushToTalk` (`docs/voice.md`), which `BackgroundApp` builds with the devices and the speech-to-text's loader it is handed (`VoiceParts`) and a `Recogniser`, switches on at the start when the setting says so and from the tray, and switches off in the shutdown's first step, so that the chat's mute key is never left down. Its state changes the tooltip's second line. What a clip said is posted to the dispatcher, where `CommandRunner` carries it out through the input queue (`docs/voice.md` "Carrying Out a Command").

**The input queue** (`InputQueue`, `docs/bindings.md` "Sending") sends every game action, on a loop of its own that `RunAsync` starts with the others and the shutdown's first step completes, so that a press queued sends its key ups before the app ends. It sends through `TelemetryActions` where the telemetry service takes the action: the list is read when the connection first answers and forgotten when the game stops. The actions it sends don't reach the assumed state yet (#154).

The report is not derived by the background app in Phase 1: the console commands derive it from the file. The derived readings that later phases show are computed by the background app: from the game-state layer, as the hydrogen at this burn (`HydrogenEndurance`), or from the same records, as the fuel a leg usually takes (`docs/voice.md` "The Callouts").

## The Projects

The code is split into projects by layer, each referencing only those below it, and all linked into the one native executable (ADR 0011). A `using` that crosses a layer is then a build error, not a matter of care.

| Project | Folder | Holds | References |
| --- | --- | --- | --- |
| `Quartermaster.Core` | `src/Quartermaster.Core/` | `Logging`, `Scheduling`, `GameState`, and `Game` without its sources: finding the game (`GameDetection`, `WindowsGameProcess`), `GameInstall`, `GameVersion`, `Bindings` and `Input` (`docs/bindings.md`) | nothing |
| `Quartermaster.Game.Telemetry` | `src/Quartermaster.Game.Telemetry/` | the telemetry code (`docs/telemetry.md`), with the capture's format and without its commands | `Quartermaster.Core` |
| `Quartermaster.Game.GameLog` | `src/Quartermaster.Game.GameLog/` | the `Game.log` code (`docs/game-log.md`) | `Quartermaster.Core` |
| `Quartermaster.Ledger` | `src/Quartermaster.Ledger/` | the ledger (`docs/ledger.md`): its input, the recorder, the file with its source-generated JSON, and what is derived from the records | `Quartermaster.Core` |
| `Quartermaster.Voice` | `src/Quartermaster.Voice/` | voice (`docs/voice.md` "Where the Code Lives"): push-to-talk, the buttons' reading with Raw Input, the microphone's capture with WASAPI, the speech-to-text with `whisper.cpp`, the phrase table and its matching, carrying out a command, the keys, and what the app says: the clips, the voice with sherpa-onnx, the playback with WASAPI and the queue of what is said | `Quartermaster.Core` |
| `Quartermaster.Places` | `src/Quartermaster.Places/` | the store of places and its queries (ADR 0018, `docs/locations.md` "The Store" and "Answering From the Store"): its records, its file with its source-generated JSON, finding a place by name, a place's description, the place an entity name stands for, and the nearest with a service | `Quartermaster.Core` |
| `Quartermaster.GameData` | `src/Quartermaster.GameData/` | the game's data read from its archive (ADR 0018, `docs/locations.md` "The Code"): `Data.p4k`'s directory and entries (`P4kArchive`), CryXmlB (`CryXml`), the DataForge database (`DataForgeDatabase`), and the extraction of the places (`PlacesExtraction`), for the bindings tool and `places update`. It runs only in a command's process | `Quartermaster.Places` |
| `Quartermaster` | `src/Quartermaster/` | the executable: `App` with the adapters and the wiring, the console commands (the telemetry ones included), `Reports`, `Labelling` and `Recordings` | all of the above |
| `Quartermaster.DefaultBindings` | `src/Quartermaster.DefaultBindings/` | the developer's tool that extracts the default bindings from the game's archive (ADR 0006, `docs/bindings.md` "The Tool"), a JIT executable that is not shipped | `Quartermaster.GameData`; no project of the app's references it |
| `Quartermaster.Tests` | `tests/Quartermaster.Tests/` | every test, in folders that mirror the code's, the tool's in `DefaultBindings/` | every project |

- **Each project is named after its namespace**, so that a type kept its namespace when it moved: `Quartermaster.Game.Telemetry`'s, `Quartermaster.Game.GameLog`'s and `Quartermaster.Ledger`'s root namespaces are their names.
- **No sideways references**: the telemetry, `Game.log`, ledger and voice projects never reference each other, so that a source can change without touching another, and the ledger knows no source (ADR 0010). The adapters in `App` join them, and the Phase 3 report window can reference `Quartermaster.Ledger` without the game's sources. `Quartermaster.Core` holds several layers, so its root namespace is `Quartermaster`, and its folders name the rest.
- **Only what another project calls is `public`**; the rest is `internal`. `InternalsVisibleTo` names only `Quartermaster.Tests`, so that no project of the app's reaches into another. `scripts/check.ps1` fails on any other, in a project file or as an attribute in the code, so that the rule can't drift.
- **A library sets `IsAotCompatible`**, so that the AOT and trim analysers run on it as `PublishAot` runs them on the executable. Only the executable publishes.
- **The settings the projects share** are in `Directory.Build.props`, and the packages in `Directory.Packages.props`.

## Where Its Files Live

Every file the app writes is in its folder under the player's local application data, `%LOCALAPPDATA%\Quartermaster`, from `Environment.SpecialFolder.LocalApplicationData` (DATA-1). That folder is neither synced nor backed up by default, and belongs to the player's account alone (T15, T19).

| File | What it is | Written by |
|---|---|---|
| `ledger.jsonl` | The ledger: its records, one JSON object a line (`docs/ledger.md`) | The background app and `label` |
| `quartermaster.log` | The app's log, started afresh at each start | The background app |
| `quartermaster.1.log` | The previous run's log | The background app, at its start |
| `settings.json` | The settings | The background app, from the tray menu, and `voice pick` and `voice clear` |
| `cache\` | The telemetry definitions per channel (`docs/telemetry.md` "The Definitions") | Any part that loads them |
| `clips\` | The prerecorded clips, with `clips.txt` naming each one's words and voice (`docs/voice.md` "The Clips") | `quartermaster voice clips` |
| `places\<CHANNEL>.json` | The store of places for a channel, built from the player's own `Data.p4k` (`docs/locations.md` "The Store"), and its temporary file while it is written | `quartermaster places update` |

- **The folder is created with `Directory.CreateDirectory`**, and takes the access Windows gives a new folder there. The app sets no access list on it or its files (DATA-2).
- **The speech model is here**, as `ggml-base.en.bin` (`docs/voice.md` "The Speech Model"), and **the speaking voice's files** in `kokoro\` here: `model.onnx`, `voices.bin`, `tokens.txt` and `lexicon-gb-en.txt` (`docs/voice.md` "The Speaking Voice"). `quartermaster setup` fetches them on the player's consent, or the player places them by hand (`docs/voice.md` "Setting Voice Up"). The background app only reads them, and checks them before each load.
- **A download not yet checked** is a temporary file here, `<name>.<random>.download`, and Kokoro's archive is unpacked into a temporary folder here, `kokoro-setup.<random>`. Both are deleted once setup is done with them, and one a crash left behind is deleted at the next setup.
- **The cache is here.** `AppFolder.Cache` is `cache\` in the app's folder, so that the app writes nothing beside its executable. The executable hands it to `TelemetryDefinitions`, so that the telemetry code knows no folder of the app's.
- **No file of the app's is in the game's folders** (GAME-4), and the app opens the game's files read-only, sharing read, write and delete (GAME-3).
- **The project's Claude settings deny reading the folder** (DEV-8): `.claude/settings.json` holds `Read(~/AppData/Local/Quartermaster/**)` among its denied permissions.

## The Ledger's File

The background app writes the ledger while the game runs, and the console commands read it at any time, and `label` appends its answers to it. So the file is opened only for as long as one read or one write takes, by one process at a time.

- **A write** opens the file for appending with no sharing (`FileShare.None`), writes the whole batch, flushes it through to the disk (`Flush(flushToDisk: true)`), and closes it. Only then are the records recorded (DATA-8). No sharing means at most one writer at a time, whichever process it is (DATA-11).
- **A write starts on a line of its own**: when the file does not end with a line break, as after a crash in the middle of a write, a line break is written first, so that the torn record stays a line apart and the next is whole.
- **A read** opens the file for reading, sharing read only (`FileShare.Read`), reads it whole into memory, and closes it. A writer can't open it meanwhile, so a read never sees half a write, and an unterminated last line is a torn record, set aside, and counted (DATA-9).
- **A busy file** is opened again every 50 ms for up to 5 seconds. Years of play load in well under a second (`docs/brief.md` "The Ledger"), so the wait is short. A write that still fails, or fails for another reason, such as a full disk, keeps its records in the queue for the next batch, logs the exception by its type (DATA-6), and shows a problem in the tray. A read that still fails ends the command with exit code 1.
- **A write that fails part-way leaves nothing behind**: the file's length is noted once it is open, and a failed write sets it back to that length before the error goes on, so that the lines that reached the disk are not there twice when the queue is written again. When the disk refuses that too, the lines stay, and the derivations take them as repeats: a `session.start` at the open session's start is the same session, and a session that is there twice keeps its first, so that one repeated record never stops the report.
- **Nothing rewrites a record** (DATA-10). A label is a later record of its own, which `label` appends. No part of the app opens the file for anything but appending and reading, and setting a failed write back removes only the bytes that write added.

## The Settings

`settings.json`, read at the start of each process and again when voice is switched on, and written by the background app when the player changes one from the tray menu, and by `voice pick` and `voice clear`.

- **What they hold**: whether the app starts with Windows (on unless the player turned it off), whether debug lines are logged (off), the game's folder, as an override for when Windows refuses the process's path (`docs/game.md` "The Folder and the Channel"), and for voice whether it is on (`voice`, off), the push-to-talk buttons (`privateButton`, `sharedButton`) the chat's mute key (`muteKey`, `f13`), as `docs/voice.md` "Picking a Button" says, and whether the callouts and the debriefs play (`callouts`, `debriefs`, both on), as `docs/voice.md` "Silencing" says.
- **Each write reads the file again and changes only its own setting** (`SettingsStore.Update`), so that the background app and a console command never overwrite each other's change.
- **Written with source-generated `System.Text.Json`**, with no reflection, through a temporary file that is flushed to disk (`Flush(flushToDisk: true)`) and then replaces the old one, so that a crash or a power cut leaves the old settings or the new, never half of either.
- **A file that can't be read** is logged by the exception's type, left as it is, and the defaults are used until the player changes a setting.
- **No secret is ever a setting** (DATA-15, from Phase 2).

## The App's Log

The background app logs to `quartermaster.log` through `AppLog` (`src/Quartermaster.Core/Logging/AppLog.cs`), which keeps the previous run's and writes the profile folder as `%USERPROFILE%`. It stays on `AppLog` rather than `Microsoft.Extensions.Logging` (#35), since the app is not on the Generic Host ("The Wiring"), no package is needed, and it already meets the ground rules.

- **What happened, and no values** (DATA-5): kinds, counts and durations, never an amount, a name, an ID, a location, or a frame or line. An exception that may carry input is logged by its type and the method that raised it (DATA-6). `AppLog.Describe` gives that text, with the method taken from the stack trace's first line up to its parameters, and the same for the exception within it. `AppLog.Error` writes an exception only through it, and no call logs an exception's message.
- **The first line names the version**, `0.2.0+<sha>`, with `.dirty` for a build from uncommitted changes, as `Directory.Build.props` stamps it. The app reads it from `BuildVersion.Informational`, a constant the project's `WriteBuildVersion` target generates after the SDK has stamped the informational version, so that nothing reads an attribute at run time. A test checks the constant against the assembly's informational version.
- **The garbage collections** of each generation since the app started are written as the app starts, every 5 minutes and at the shutdown's first step (`CollectionCounts`), as `Garbage collections: gen 0 N, gen 1 N, gen 2 N`, so that "Measuring" can read them.
- **A line after the log is closed** is dropped: `Dispose` sets a flag under the writer's lock, and a later line does nothing, so that a thread that logs late, such as the telemetry connection's while the app shuts down, never throws.
- **The console commands log to the console**, as `telemetry-watch` does, and never to `quartermaster.log`, so that a command never rotates the background app's log.

## Shutting Down

The app ends on Quit, at the end of the Windows session (`WM_ENDSESSION`), and on Ctrl+C or the console closing when it was started from a terminal. Each takes the same path, `AppShutdown.ShutdownAsync`, whose steps run once however many ways the app ends at once, so that no record already read is lost:

1. **Nothing new is read.** The detection's job stops. `Game.log` is read once more, so that its last lines, such as leaving the server, are not lost, and then its job stops. The telemetry connection is stopped, and the frames it already decoded are posted.
2. **The recorder is stopped**, and writes what `docs/ledger.md` says a stop writes, so that a session cut short by a shutdown is told apart from one the player left.
3. **The dispatcher completes**: the items already posted run, and the last batch is written as "The Ledger's File" says.
4. **The log says the app stopped**, with the count of records written and of any left unwritten, and is closed. Then the tray icon is removed and the process exits.

- **One deadline**: the steps share one deadline of 4.5 s (`AppShutdown.Deadline`), counted from the shutdown's start, and each waits only for the time left of it: the first step, the connection's posting of its frames, and the dispatcher's last batch. So a quick first step leaves the ledger's write more time, and steps that hang can't add up past what Windows waits. Once it has passed, the log says the last records were not written in time, and step 4 still runs.
- **At the end of the Windows session**, Windows ends the process once the handler of `WM_ENDSESSION` returns, so the handler waits for these steps, for up to 5 seconds (`AppShutdown.EndSessionWait`). The deadline is inside it, with room for the last log line and the tray icon's removal. A record is written within a batch of being read, so the steps take far less.
- **From a terminal**, the console's signals are handled with `PosixSignalRegistration`, since `Console.CancelKeyPress` sees only Ctrl+C and Ctrl+Break. SIGINT (Ctrl+C, Ctrl+Break) starts the steps. SIGHUP (the console closing) and SIGTERM (logoff or shutdown) wait for them, for up to 5 seconds, since Windows ends the process once their handler returns.
- **A shutdown at any moment ends the app**, even one before the tray icon exists, such as Ctrl+C while a large ledger is read. The dispatcher runs before the ledger is read, so that the steps can run. The recorder's resume and the detection's start are one item, which does nothing once a shutdown has begun, since the shutdown posts its first step only after it yields and the item can run before it. The tray is not started once a shutdown has begun, and a close that comes before its window exists is kept, and closes the window as soon as it is created.
- **A crash, a kill or a power cut** loses at most the records of the batch not yet written, and leaves at most one torn record, which the next read sets aside (DATA-9). Each record written before it is safe (DATA-8).
- **An exception is logged by its type and the method that raised it** (DATA-6), wherever it ends up:
  - **On the dispatcher**, an item or a batch's write that throws is logged and the loop goes on, so that later items still run. A write to the ledger that fails in any way keeps its records and shows the ledger's problem in the tray ("The Ledger's File").
  - **At the top of a thread**, it is logged through `AppDomain.UnhandledException`, whose handler waits for the steps, for up to 5 seconds, before the runtime ends the process.
  - **In a task nothing awaits**, it is logged through `TaskScheduler.UnobservedTaskException`, and the app goes on.

## Measuring

The targets are the brief's ("Runs on Its Own"): memory that never grows over a session, few garbage collections, and without voice under 30 MB working set and under 0.5 % of one core while recording. `pwsh scripts/measure.ps1` measures them on the published app (`pwsh scripts/publish.ps1` first), so that it is the executable the player runs that is measured, and not a debug build.

- **While recording**: start the published app, play with it running, and run `pwsh scripts/measure.ps1 -Minutes 30` in another terminal. It samples the app's working set and private bytes every 5 seconds (`-IntervalSeconds`), and takes its processor time at the first sample and the last. It reports the peak and the average working set, the growth, the CPU as a share of one core over the whole time, and the garbage collections. The game's running and the stream's answering are what make it recording.
- **Idle**: with the game not running, the same command measures the app idle. `-Launch` starts the published app, waits 5 seconds so that its start-up is not counted, measures, and stops it, so that the idle app is measured with nothing else to set up. It starts with voice on or off as the settings say.
- **With voice on**, `-WithVoice` leaves out the 30 MB target, which is the app's without voice; the growth, the CPU and the collections are judged all the same.
- **The growth**: the samples after a warm-up of 2 minutes (`-WarmupMinutes`) are cut into quarters, and the memory grows when the last quarter's average is above the first's by more than 2 MB or 2 % of the first, whichever is larger, for the working set or the private bytes. Quarters, not the peak, so that one short rise, such as a recognition's, is not taken for growth; the private bytes too, since Windows can trim the working set while the app's own memory still grows. It needs 8 samples after the warm-up, or it is not judged. `-Id` measures any process by its id instead, as a dry run of the rule: a PowerShell process that adds 1 MB a second gives `GROWS` with +81 MB over 2 minutes, and one that sleeps gives `flat`.
- **The garbage collections** are read from the app's log ("The App's Log"), so that no package, no EventPipe session and nothing attached to the process is needed, and a session can be read after it ends. The last line before the measuring began, or else the first during it, and the last during it give the collections an hour of each generation between them. A query over the single-instance channel was not chosen, since it adds a protocol to the app for a figure the log already holds.
- **The output** is one line, with no process id, path or name, so that it can be pasted into an issue (`CLAUDE.md` "Ground Rules"). It exits 0 when every target is met and the memory is flat, 1 when a target is missed or the memory grows, and 2 when the app can't be measured. Gen 2 collections are reported without a target until the idle runs have measured them (#166).
- **A target missed** is filed as a `bug`, with the line the script printed.

### With Voice

Voice's models are loaded as voice is switched on and held until it is switched off (ADR 0013, ADR 0017), so they are measured on their own, by `quartermaster voice measure` (`VoiceMeasure` in `src/Quartermaster/ConsoleCommands/`), a console command of the published executable that loads both models in its own process as the background app does, and prints figures only, with no detail of the PC.

- **What it does**: it takes the working set and the private bytes, then loads the speech model and the voice, and takes the working set after each; it measures the CPU idle with both loaded; it recognises a clip five times (`--repeats`), timing the release to the text and to the command, as `Recogniser` times them in the app's log; it speaks the first sentence of `test-speech`'s answer five times, timing the start to its first samples; then it frees both, and takes the working set, the private bytes and the idle CPU again. Each idle period is 10 seconds (`--idle-seconds`).
- **The clip** is `--clip`, a 16 kHz mono 16-bit WAV file of a command; without one, the voice speaks "Deploy landing gear." and that is resampled and recognised. **The models** are the player's in the app's folder, or `--speech-model` and `--voice-folder`, checked against their pins all the same.
- **The time to the first spoken word** of a reply in words is the release to the command, then the voice to its first samples, with the voice loaded or still to load. An answer's adds the LLM's time to its first sentence ("The Models" in `docs/voice.md`). A command's reply is a clip or the tone, which play at once.

The results, with `pwsh scripts/measure.ps1 -Launch -Minutes 1` for the app idle and `voice measure --idle-seconds 30` for voice, on the developer's PC:

| Figure | Result |
|---|---|
| The app idle, voice off | Working set peak 19.3 MB, CPU 0.05 % of one core: both targets met |
| The speech model loaded | +201 MB working set, loaded in about 0.4 s |
| The voice loaded too | +510 MB more, 723 MB in all, loaded in about 1.5 s |
| Idle with both loaded | CPU 0.00 % of one core |
| Recognising a 1.5 s command | Release to text and to the command 208 ms (median of 5); about 4 cores, its 4 threads, while it runs; matched 5 of 5 |
| The voice to its first samples | 536 ms for a sentence of 23 words (median of 5), 7.6 s of speech made a second; about 4 cores while it runs |
| Release to the first spoken word, with no LLM | 744 ms with the voice loaded, 2.2 s with it to load |
| Both freed again | Working set +61 MB and private bytes +50 MB over before loading; CPU 0.00 % of one core |

- **The voice's memory is not given back when it is freed**: the speech model gives back all but 4 MB, but sherpa-onnx and onnxruntime keep about 50 MB committed. Each further load and free adds 2 to 4 MB, and every few a step of about 90 MB: after 20 the app held about 160 MB over what it held before loading. Unloading their DLLs, compacting the heaps, `HeapOptimizeResources` and the segment heap together still leave about 32 MB. So the voice is loaded once as voice is switched on, and freed only as it is switched off (ADR 0017): voice off after it was on holds about 80 MB until the app restarts, as the brief accepts, and the CPU target is met.
- **After a recognition**, its threads spin for about 0.2 s of CPU before they sleep, so a short idle period just after one shows a share above 0; over 30 seconds it is under 1 %, and it does not recur.
- **The voice-on app idle and the times in the running app** are checked with the developer's own button and microphone, on #156's list under #146.

## The Console Commands

The player's commands, beside the developer's `telemetry-schema` and `telemetry-watch` (`docs/telemetry.md` "Watching the Stream"), whose code is in `src/Quartermaster/ConsoleCommands/Telemetry/`, and `send`, which sends one game action to try a binding (`docs/bindings.md` "Trying a Press"), so that the telemetry code holds no front end (ADR 0011). Each is a `System.CommandLine` command (ADR 0007), runs whether or not the background app runs, and exits with 0 for success, 1 for a failed result, and 2 for wrong arguments.

- **`quartermaster report`** reads the ledger ("The Ledger's File"), derives the runs and the reports from its records, prints them, and exits. It never writes the ledger. Text from the game is cleaned of control and invisible characters before it is printed (GAME-13). It says how many records it set aside, and how many entries wait for a label. The code is in `src/Quartermaster/Reports/`: `ReportCommand` reads the file, `LedgerMeasures` and `LedgerLegs` in `src/Quartermaster.Ledger/` work out every figure, and `ReportWriter` only lays them out.
  - **What it prints**: aUEC per hour with its spread, by activity, by ship and by contract faction, for all time and then each month; each ship's running costs by kind with its hours flown and its cost per hour flown, over the same periods, and how much of them counts against runs; the runs behind the figures, each with its start, activity, ship, faction, title, hours, profit net of its running costs and rate; the open runs with their costs so far and their age; the changes made while the app was not recording; the running costs outside runs; the totals kept apart; and the fuel between stops, as a share of the tank, by ship, route and kind of fuel, each route beside its return, with the game's versions a route's legs span, then the legs with an unnamed stop and the spoiled legs counted by reason. A stop is named by the stores of places in the app's folder where one knows it, and as the ledger keeps it otherwise (`docs/locations.md` "Stops Named by the Store").
  - **Text cleaning** is `ConsoleText.Clean`: it replaces each control character (Unicode category Cc, the C1 controls and the escape character among them), each line or paragraph separator, each bidirectional control and each invisible format character with `?`, so that a title, a faction or a ship's name can't move the cursor, rewrite the screen, set the clipboard, or hide or reorder what is shown. The ranges are GAME-13's, held by code point in one `SearchValues<char>`, so that a reviewer sees every one and the source holds no invisible character. Text with none of them is returned as it is. Every text from the game that the report prints goes through it.
  - **The tables** pad each column to its widest cell, counted in text elements, so that a combining accent does not shift a column. An East Asian wide character takes two columns in a terminal but counts as one, so a name of them would misalign its row; the game's names are Latin, so that is left as it is. A table with no rows prints nothing.
- **`quartermaster label`** reads the ledger, asks about each kind of entry the rules can't place, one kind at a time, and appends each answer as a record of its own as soon as it is given (DATA-10), so that a label survives the player closing the terminal half-way. The question and the answers are `docs/ledger.md`'s. The code is `LabelCommand` in `src/Quartermaster/Labelling/`.
  - **The dialogue** is typed numbers: the kinds are listed with the most entries first, each entry with its local time, amount, ship and the stop's name; `s` skips a question and `q`, or the end of the input, stops. Every text from the game goes through `ConsoleText.Clean` (GAME-13).
  - **A kind answered whole** stores one `label` for the kind. **Answered entry by entry** it stores one for each entry, by its time and amount, and a new entry of the kind is asked about again, since only the entries answered are placed.
  - **After the unplaced entries**, the running costs of unknown kind are asked by stop, the charges within 10 minutes of each other in one session and ship, each answered for itself. A skipped charge stays unknown and is asked about again the next time.
  - **It appends only**: the file is opened for the one write, which waits while the background app writes (`LedgerFile.AppendAsync`), and no raw event is touched (DATA-10, DATA-11).
- **`quartermaster voice pick private|shared`** and **`quartermaster voice clear private|shared`** pick a push-to-talk button with one press, or forget it, as `docs/voice.md` "Picking a Button" says. **`quartermaster voice check`** lists the fixed phrases whose action has no keyboard binding, with the player's bindings while the game runs and the defaults while it does not, as `docs/voice.md` "The First List" says. **`quartermaster voice clips`** makes the prerecorded clips, and **`quartermaster voice test-speech`** plays one and speaks a made-up answer, as `docs/voice.md` "The Clips" says. **`quartermaster voice mute-key`** checks the voice chat's mute key against the game's bindings and offers a free one, and with `--send` or `--test` sends or holds it, as `docs/voice.md` "Muting the Chat" says. **`quartermaster voice measure`** loads voice's models and measures them ("With Voice" under "Measuring"). **`quartermaster voice measure-llm --set <file>`** runs the made-up commands and questions against the real API with the player's key, as `docs/voice.md` "The Models" says. The code is `VoiceCommand` in `src/Quartermaster/ConsoleCommands/`.
- **`quartermaster setup`** fetches voice's model files that are missing or fail their check, once the player has seen each download's size and host and said yes, then checks what is in place and offers to make the clips and play the test speech, as `docs/voice.md` "Setting Voice Up" says. It exits 0 when every model file is in place at the end, and 1 when one is not. The code is `SetupCommand`, with `ModelDownloader` and `TarExtractor`, in `src/Quartermaster/ConsoleCommands/`.
- **`quartermaster places update`** builds the store of places for one channel from its own `Data.p4k`, once after each patch, and prints one line; **`quartermaster places status`** says each store's build and whether it matches the game's, as `docs/locations.md` "The Command" says. `--game-folder` names the channel's folder. The code is `PlacesCommand` in `src/Quartermaster/ConsoleCommands/`, which runs the extraction in `Quartermaster.GameData`, so that the archive code runs only in this short-lived process.
- **`quartermaster key set|remove anthropic`** and **`quartermaster key status`** keep the LLM's API key in Windows' Credential Manager, forget it, or say whether it is set, as `docs/voice.md` "The Keys" says. The key is read without echo and never printed. The code is `KeyCommand` in `src/Quartermaster/ConsoleCommands/`.
- **They read a ledger the background app is writing**: each read is a snapshot of the records written by then, and a write that comes while they read waits until the read is done. So the report is of everything recorded up to the moment it was asked for.
- **The tray menu opens them in a terminal**: it starts the executable again, with the command and `--keep-open`, through the shell, which opens a new console in the player's default terminal (`Launcher`, "The Wiring").
- **Their console is `ConsoleSession`'s**, in `src/Quartermaster/ConsoleCommands/`, which both commands run through, so that neither borrows from the other or from the tray's interop:
  - **`--keep-open`** is its option, and the name the launcher passes. With it, the command waits for Enter before it exits, so that the window stays until the player has read it.
  - **A window of its own**: with no console, as when the tray menu started it and the manifest's detached policy gave it none, it opens one (`AllocConsole`, its own `LibraryImport`) before the command prints, and points the standard streams at it.
- **They are short-lived processes of their own**, so that the background app opens no endpoint and loads no report code (ADR 0008).
