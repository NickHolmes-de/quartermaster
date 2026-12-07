# The Background App

How the app runs on its own: one process with a tray icon, started with Windows, that waits for the game and records while it runs (`docs/brief.md` "Runs on Its Own"). It covers one executable as both the app and the console commands, the UI executable it starts, the process, the tray icon, its states, and how it shuts down. The report is read in the console until the overlay's phase (ADR 0008). The code is in `src/Backend/Quartermaster/`, on the layers beneath it in the other projects ("The Projects" in `docs/app-wiring.md`). The records themselves, what the recorder subscribes to and what it writes, are `docs/ledger.md`.

The app's windows are a second executable, which only the background app starts ("The UI Executable"). Its parts are documents of their own, so that a task reads only what it needs: how its parts are wired and the projects the code is split into in `docs/app-wiring.md`; the pipe the UI process talks to in `docs/app-pipe.md`; where its files live, the ledger's file, the settings and the app's log in `docs/app-files.md`; how it is measured in `docs/app-measuring.md`; and the console commands in `docs/app-commands.md`.

## One Executable, Two Faces

The background executable (ADR 0001), `Quartermaster.exe`, is both the background app and the console commands (ADR 0007). Running it with no command starts the background app. Running it with a command, such as `report`, runs that command and exits.

- **A console program** (`OutputType` `Exe`), so that a command typed in a terminal prints in that terminal and the shell waits for it to end.
- **Its manifest sets the console allocation policy to `detached`** (`consoleAllocationPolicy` in the application manifest), so that Windows gives it no console when it starts from Explorer or the Run key, and the background app shows no window. A command typed in a terminal still inherits that terminal's console.
- **This needs Windows 11 24H2** (build 26100) or later. Older Windows ignores the setting, and the background app then opens a console window that stays open while it runs (#39).
- **The manifest is embedded in the published executable**, with the icon the tray shows, through `ApplicationManifest` and `ApplicationIcon`, which NativeAOT carries into the native image. The publish (#13) checks both are there.
- **The speech-to-text's DLLs ship beside it**: `whisper.dll`, `ggml.dll`, `ggml-base.dll` and the `ggml-cpu-*.dll` variants of the pinned `whisper.cpp` release, which `scripts/publish.ps1` copies into the output (ADR 0013). They are loaded as voice loads at the start, after each passes its check (DEV-13, `docs/voice-listening.md` "The Speech Model"), so that the app still runs, without voice, when one is missing.

## The Process

- **One instance.** At its start, the background app creates the named mutex `Local\Quartermaster.BackgroundApp`, before it opens its log, so that a second start never rotates the first one's log. If the mutex is already held, the second start exits with code 0 and does nothing else. `Local\` is the player's own session, and the ledger's file has its own guard (DATA-11, "The Ledger's File" in `docs/app-files.md`).
- **Started with Windows**, through the per-user Run key: the value `Quartermaster` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, holding the executable's full path in quotes.
  - The first start of the background app writes it, since the brief asks for the app to start with Windows, and the tray menu shows that it did.
  - The tray menu's "Start with Windows" turns it off and on. The choice is kept in the settings, so that a value the player turned off is never written again.
  - At each start with the choice on, a value that names another path, after the executable has moved, is written again with the current path.
  - Turning the app off in Windows' own Startup apps page is the player's choice too: the app never overrides it.
- **It keeps out of the game's way**: it sets its process to below-normal priority and asks Windows for EcoQoS (`SetProcessInformation` with `ProcessPowerThrottling`), so that it never competes with the game for a core. The working set and CPU are measured against the targets in #23.
- **Win32 is called through `LibraryImport`**, since WinForms and WPF are not AOT-compatible (ADR 0001): the mutex, the window and its message loop, the tray icon and its menu, the Run key and the process settings.

## The UI Executable

The app's windows live in a second executable, `MagsUI.exe`, which only the background app starts and which does nothing substantive itself (ADR 0043). It holds the settings window, the report window and the overlay as they are built. So far it shows one window, which says whether it reached the background app. The code is in `src/UI/MagsUI/`.

- **Avalonia 12**, with its Windows platform, the Skia renderer and HarfBuzz's text shaping, and the Fluent theme, pinned in `Directory.Packages.props`. Avalonia's other platforms are not referenced. **Bindings are compiled only** (`AvaloniaUseCompiledBindingsByDefault`, with `x:DataType` on each view), so that none is resolved by reflection.
- **A NativeAOT executable of its own**, a Windows program with no console, published by `scripts/publish.ps1` beside the background app's, with Avalonia's native DLLs (`libSkiaSharp.dll`, `libHarfBuzzSharp.dll` and ANGLE's `av_libglesv2.dll`), the same version stamped and the privacy scan run over it. It publishes with no AOT or trim warning. Its size and start are in `docs/app-measuring.md` "The UI Executable".
- **It references `Quartermaster.Protocol` alone**, for the pipe's protocol, never a project of the backend's, and `scripts/check.ps1` enforces it (`docs/app-wiring.md` "The Projects").
- **Started from the tray's "Settings…"** (`IAppCommands.OpenSettings`, `Launcher.OpenUi`), directly, never through the shell, from the folder of the background app's executable.
- **One instance.** At its start it creates the named event `Local\MagsUI.Show`, then the named mutex `Local\MagsUI` (`UiInstance`). A second start that finds the mutex held lets any process take the foreground (`AllowSetForegroundWindow`), sets the event and exits with code 0. The first, waiting on the event, restores its window if it was minimised and activates it.
- **It runs only while its window is open**: closing the window ends the process. The guard is given up as the window's app exits, before the process ends, so that a start in that moment opens a window of its own rather than asking a process that is ending.
- **At normal priority**: it sets its own priority class as it starts, since it would otherwise inherit the background app's below-normal one ("The Process"), and a window the player is using should not wait on the game. Its targets beside the game are still to be set (`docs/app-measuring.md` "The UI Executable").

**The link to the background app** (`BackgroundLink`) runs while the window is open, off the UI thread, and posts each change of its state to the window:

- **Reaching**, until the first try ends: "Reaching the background app…".
- **Connected**, once the handshake is made (`PipeClient`, "The Handshake" in `docs/app-pipe.md`): "Connected to the background app." The link then reads what the app sends, which is nothing yet, until the app closes the pipe.
- **Not running**, when no app answered, the app it held went, or the link failed in a way the pipe's own handling did not foresee: "The background app is not running. Start Quartermaster, and this window connects to it." The link tries again every 2 seconds (`BackgroundLink.RetryWait`), so that the window connects once the app starts. The window can't tell an app that is not running from one whose one connection another client holds.
- **Turned away**, when the app refused the window, or a message broke the protocol: "The background app refused this window: " and the protocol's own reason, such as the two versions. The link stops trying, since a build that differs stays different.

A state is raised only when it changes, so that the window is not redrawn at every try.

## The Tray Icon

The tray icon belongs to a hidden top-level window of the app's own, with its own thread and message loop (the UI thread). The window is top-level and not message-only, so that it receives `TaskbarCreated`, which tells it to add the icon again after Explorer restarts, and `WM_QUERYENDSESSION` and `WM_ENDSESSION`, which tell it Windows is shutting down ("Shutting Down").

- **The icon and its tooltip show the state** ("Its States"): waiting for the game, recording, with the game's channel (`LIVE`, `PTU`), or a problem, named, and voice's state on a second line (`docs/voice.md` "The App's States"). Once voice has loaded, while the universe's file is missing, of an older format or from another build, a third line says so: "Game data: not built yet", "Game data: update needed" or "Game data: update after the patch" (`docs/locations.md` "Knowing When to Update"). It is a note, not a problem. The tooltip holds no value from the game or the ledger. Until the app has an icon of its own (#40), the icon is the system's and only the tooltip shows the state.
- **A problem** is something the player can act on: the ledger can't be written, or telemetry is not switched on. It shows as the icon's problem face and its tooltip, and once as a notification, with no value in it.
- **The menu**, on a right click:
  - **Report**: opens the report in a terminal ("The Console Commands" in `docs/app-commands.md`): it starts the executable again with `report --keep-open` through the shell, which opens a console in the default terminal.
  - **Label entries**: opens `quartermaster label` in a terminal.
  - **Switch on telemetry**, shown only when the setup check finds it off: adds what is missing, on the player's click, never on the app's own (`docs/telemetry.md` "The Setup Check"). This appends to the channel's `user.cfg`, the one write into the game's folders that GAME-4 allows (#38).
  - **Try voice again**, shown only while voice failed to load and is not loading, which loads it again with the settings read again (`docs/voice.md` "Loading Voice"). There is no item that switches voice on or off (ADR 0030).
  - **Callouts** and **Debriefs**, each with a check mark, **Pick push-to-talk buttons**, which opens `quartermaster voice pick private` in a terminal, and **Set up voice**, which opens `quartermaster setup` in one, so that a player who sees a missing model or "no speaking voice" on voice's line has one place to go (`docs/voice.md` "The App's States" and "Setting Voice Up").
  - **Update game data**, shown only while the game data's note shows: opens `quartermaster game-data update` in a terminal, with `--game-folder` and the folder `GameFolders.Find` gives (the running game's, the setting's, or LIVE in the default install folder, `docs/game.md` "The Folder and the Channel").
  - **Settings…**: starts the UI executable from beside the background app's, which brings its window forward when it is already open ("The UI Executable"). An executable that can't be started, as in a build that was not published, is logged with Windows' error code, and no path.
  - **Start with Windows**, with a check mark ("The Process"). A click writes the Run key first, then the settings. The check mark and the setting change only when both are written. If the Run key can't be changed, nothing changes. If the settings can't be written, the Run key is put back, so that the file and the key never disagree. Either failure is logged without the path or the key's value, and the menu offers the change again, since the tray has no way to say it.
  - **Open the data folder**: opens the app's folder in Explorer ("Where Its Files Live" in `docs/app-files.md`).
  - **Quit**: stops the app as "Shutting Down" says.
  - **The status lines**, greyed out, first in the menu, repeat the tooltip's lines: the app's state, voice's, and the places' note when there is one.
- **The UI thread changes no state.** A click posts its work to the dispatcher, and the dispatcher posts each change of the icon back to the UI thread, so that state stays on the dispatcher alone (`docs/game.md` "The Game-State Layer"). A change raised on another thread, as the speaker's notes, the LLM's key refused, push-to-talk's status or the ledger's write failing, posts the tooltip's working-out to the dispatcher (`BackgroundApp.PostTooltip`), so that the tooltip reads the state there and the tooltips reach the tray in the order of the changes, never an older one after a newer. The menu's check marks read the settings, which the dispatcher replaces whole, from a `volatile` field. The tooltip's text is set from the dispatcher and read on the UI thread, so it is `volatile`. A message that can't be posted to the window is logged with the last error's code.

## Its States

- **Idle**, while the game is not running: `GameDetection` checks for the game's process every 5 seconds, and nothing else runs (`docs/game.md` "Finding the Running Game"). The dispatcher, the scheduler and the UI thread each wait until something wakes them.
- **After the PC wakes from sleep**, the scheduler's wait ends on its own timer, and nothing makes the jobs due at once: no job waits longer than the detection's 5 seconds (`Game.log`, the recorder's confirmation and, while the stream is up, the callouts' clock run every second), so each runs within that of the wake.
- **Recording**, from the game's process appearing to its going: the telemetry stream is read, `Game.log` is tailed, and the recorder writes the ledger throughout. A session, from joining a server to leaving it, is the recorder's concern within this state (`docs/ledger.md`).
- **Stopping**, from Quit or the end of the Windows session to the process's exit ("Shutting Down"). Nothing new is read, and what was read is written.

A lost telemetry connection is no change of state: the connection is retried with a growing wait while the game runs (GAME-7), and the recorder notes the gap as `docs/ledger.md` says.

What the tray's tooltip shows of the state is `AppStatus`, the C# union `AppStatus(Idle, Recording, LedgerProblem)`, worked out by `BackgroundApp` at each change: a ledger that can't be written ("The Tray Icon") before the game running, before idle. Only `Recording` holds the game's channel, so that an idle status with a channel can't be made, and the tooltip's text is a switch over the cases, so that a new one is a compile error until it has a text.

## Shutting Down

The app ends on Quit, at the end of the Windows session (`WM_ENDSESSION`), and on Ctrl+C or the console closing when it was started from a terminal. Each takes the same path, `AppShutdown.ShutdownAsync`, whose steps run once however many ways the app ends at once, so that no record already read is lost:

1. **Nothing new is read**, and only what must happen at once happens, on the dispatcher, each part's step on its own (`ShutdownStep`), in this order:
   - the pipe to the UI is closed, so that the UI asks for nothing once the app has begun to stop (`docs/app-pipe.md`);
   - the ledger's sources: the detection's job stops; `Game.log` is read once more, so that its last lines, such as leaving the server, are not lost, and then its job stops; the telemetry connection is stopped, and the frames it already decoded are posted, with the stream's end;
   - voice's: the command runner ends the LLM's exchanges and drops a command waiting, and carries out nothing after; push-to-talk is disposed: it ends a press, closing the capture and letting the mute key up, and stops reading the buttons, waiting up to 1 s for the reading thread (`RawInputWindow.EndWait`); the speech model is freed at once, or by the worker of a clip being recognised once that clip is done, which is then dropped, so that no step waits for it; the speaker is silenced (`Speaker.Silence`), its thread left to step 5; the callouts' clock stops, and the debriefs' waits end;
   - the input queue is completed, a build of the crew member's store still waiting is cancelled, and the garbage collections are logged.

   A step that throws is logged by its part's name and the exception's type (DATA-6), and the next still runs, as `GameLogSource` hands a line to each subscriber, so that one part's failure can't cost the ledger's last batch or leave a key down. From this step on, an item the tray, a timer, the store of places' watcher or an utterance posts does nothing (`AppShutdown.Stopped`), so that nothing is loaded or carried out during the shutdown.
2. **The recorder is stopped**, in an item posted after those frames, so that it takes them first, and writes what `docs/ledger.md` says a stop writes, so that a session cut short by a shutdown is told apart from one the player left. It takes nothing after that. This step runs even when the first failed or ran out of time.
3. **The dispatcher completes**: the items already posted run, and the last batch is written as "The Ledger's File" in `docs/app-files.md` says.
4. **The input queue ends**: it sends what was queued before the first step completed it, for the time left of the deadline. It is then cancelled, and waited for up to 0.2 s (`AppShutdown.LetGoWait`), so that the press being sent and every hold whose release was not sent let their keys go (`docs/bindings.md` "Sending").
5. **Voice's threads end and its models are freed**, off the dispatcher, for the time left: the speaker's thread is joined, a load of the speaking voice is waited for, and the voice freed (`Speaker.Dispose`). These waits come after the ledger's write, since they can take seconds (a sentence being synthesised, a Kokoro load, or WASAPI's 5 s open). What has not ended by then is logged and left to the process's end.
6. **The log says the app stopped**, with the count of records written and of any left unwritten, and is closed. Then the tray icon is removed and the process exits.

- **One deadline**: the steps share one deadline of 4.5 s (`AppShutdown.Deadline`), counted from the shutdown's start, and each waits only for the time left of it: the first step, the connection's posting of its frames, the dispatcher's last batch, the input queue and voice's release. So a quick first step leaves the ledger's write more time, and steps that hang can't add up past what Windows waits. Once it has passed, the log says what did not end in time, the input queue still gets its 0.2 s to let go, and step 6 still runs.
- **At the end of the Windows session**, Windows ends the process once the handler of `WM_ENDSESSION` returns, so the handler waits for these steps, for up to 5 seconds (`AppShutdown.EndSessionWait`). The deadline and the queue's 0.2 s are inside it, with room for the last log line and the tray icon's removal. A record is written within a batch of being read, so the steps take far less.
- **Voice still loading** when the shutdown begins is left to finish on its worker: a start of push-to-talk after the first step does nothing, so that no button is read during the shutdown, and step 5 waits for the speaker's start, so that a load it overtakes starts nothing (`docs/voice.md` "Loading Voice").
- **From a terminal**, the console's signals are handled with `PosixSignalRegistration`, since `Console.CancelKeyPress` sees only Ctrl+C and Ctrl+Break. SIGINT (Ctrl+C, Ctrl+Break) starts the steps. SIGHUP (the console closing) and SIGTERM (logoff or shutdown) wait for them, for up to 5 seconds, since Windows ends the process once their handler returns.
- **A shutdown at any moment ends the app**, even one before the tray icon exists, such as Ctrl+C while a large ledger is read. The dispatcher runs before the ledger is read, so that the steps can run. The recorder's resume and the detection's start are one item, which does nothing once a shutdown has begun, since the shutdown posts its first step only after it yields and the item can run before it. The tray is not started once a shutdown has begun, and a close that comes before its window exists is kept, and closes the window as soon as it is created.
- **A crash, a kill or a power cut** loses at most the records of the batch not yet written, and leaves at most one torn record, which the next read sets aside (DATA-9). Each record written before it is safe (DATA-8).
- **An exception is logged by its type and the method that raised it** (DATA-6), wherever it ends up:
  - **On the dispatcher**, an item or a batch's write that throws is logged and the loop goes on, so that later items still run. A write to the ledger that fails in any way keeps its records and shows the ledger's problem in the tray ("The Ledger's File" in `docs/app-files.md`).
  - **In voice**, a saying that throws is logged and the speaker's queue goes on, an exchange that throws ends with "No answer came.", and a debrief whose wording throws is given in its fallback's words (`docs/voice-callouts.md` "The Rules", "What the Player Hears", `docs/voice-debriefs.md` "Without the LLM"), so that none reaches the top of a thread.
  - **At the top of a thread**, it is logged through `AppDomain.UnhandledException`, whose handler waits for the steps, for up to 5 seconds, before the runtime ends the process.
  - **In a task nothing awaits**, it is logged through `TaskScheduler.UnobservedTaskException`, and the app goes on.
