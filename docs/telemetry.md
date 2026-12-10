# The Game's Telemetry

Star Citizen's local telemetry service: its status by build, how it is switched on and checked, the service, the connection, the run, and the personal data it carries. CIG has not documented it. Players found it, and what is known comes from their projects, chiefly 7Hills Link's notes (`docs/TELEMETRY.md` in `TheBanjolorian/7hills-link`), tested against LIVE and PTU in November 2026. The app builds on it as `docs/game.md` "The Game-State Layer" says, and speaks to it under ADR 0004. The definitions have been read out of LIVE and PTU executables ("The Definitions" in `docs/telemetry-signals.md`). The stream was read on 4.10 LIVE 4.10.201.48085, over a ten-minute session on foot, seated in a ship, flying and landing. What it showed is marked "seen on LIVE".

Its parts are documents of their own, so that a task reads only what it needs: the feed, what the stream holds and what it does not show in `docs/telemetry-stream.md`; the signals and readings the app takes from it, the actions and the definitions in `docs/telemetry-signals.md`; and watching the stream, recording a session and summarising it in `docs/telemetry-recording.md`.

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

The app checks whether telemetry is switched on, and adds what is missing on the player's click, never on its own (GAME-4), so that the app changes nothing of the player's on its own judgement. The code is `TelemetrySetup`, `UserConfig` and `UserEnvironment` in `src/Backend/Mags.Game.Telemetry/Setup/`. The background app constructs it for the user's own environment (`TelemetrySetup.ForTheUser`). Its front end is the settings window: the Game Telemetry step, the first, shows its state with "Switch on" and the restart's words, and Status shows the same beside the service's state (`docs/app-ui.md` "The Settings Window"). The state is sent as a `telemetryState`, and "Switch on" is the window's action `switchOnTelemetry` (`docs/app-pipe.md` "The Settings" and "Actions"). The tray offers "Switch on telemetry" while something is missing, which opens Game Telemetry, but not while `user.cfg` can't be read, and its tooltip says telemetry is off while it is (`docs/app.md` "The Tray Icon").

- **What it reads**: the `user.cfg` of the channel found (`docs/game.md` "The Folder and the Channel"), and the user's `GRPC_CLIENT_SERVER_ENABLED` in `HKCU\Environment`.
- **Its folder** is the one the app finds for the game (`GameFolders.Find`): the running game's, then the one set in General, then LIVE in the default install folder, each only while the folder is there, passed as a function, so that the check always reads the folder last seen. With none, no folder is known.
- **A line is in effect** when the setting's last line gives it its value, as the game takes a setting's last line: a later `= 0` turns it off. The port is in effect whatever valid port it names, since 4.10 LIVE listens on 2942 anyway. A comment (`;`, `#`, `--`) is no line, a name matches whatever its case, and a value ends at a space, a tab or a `;`. The variable is in effect when it is `true`, whatever its case.
- **When it runs**: `Check()` reads one small file and one registry value, so it runs on the dispatcher: at the app's start, so that the tray's item and tooltip line are right without a window, as a window connects, with each `settingsState` sent and as the settings are read again, since the folder may have changed. `GameChanged(running)` is called at the game's start and stop (the detection's `Changed`), and checks again each time.
- **Adding**: `Add()` appends the missing lines to the end of `user.cfg`, creating it when it is missing, then sets the variable for the user when it is not `true`. It runs only from `TelemetrySwitch`, the window's action, which the player's click on "Switch on" starts. It checks again first, so that the folder is the one there now, and is refused while none is known. Its result (`AddResult`) is how many lines it appended, whether it set the variable, and why it failed, from a fixed set (`AddFailure`), so that the window says what was added and no path crosses the pipe.
  - **Every other line stays as it was**: the lines are appended, so that every byte of the file is kept. They take the file's line ends (CRLF when it has none) and its encoding from its byte order mark, and start on a new line when the file does not end with one.
  - **The variable** is set with `Environment.SetEnvironmentVariable` for the user, which writes `HKCU\Environment` and broadcasts `WM_SETTINGCHANGE`, as `setx` does. The broadcast can wait on a window that does not answer, so the adding runs off the dispatcher, and posts its result back.
  - **Afterwards**, when it wrote anything, `RestartNeeded` is true until the game next starts, since the game reads these only at its start. The restart's words are said while it is: quit the RSI Launcher fully, from its tray icon, then start the game again (`SaysRestart`).
  - **The watch**: in each game run after an adding, until the service has answered, the setup waits `AnswerWait` (2 minutes) from the run's first join of a server, `Game.log`'s `<Join PU>`, which the background app passes on as `JoinedServer()`. It starts at the join, not the game's start, since the service answers only once the player is loaded in, so that a slow load asks for no needless restart. A later join of the run leaves the wait running. If the service has not answered by then, `RestartAgain` says the restart's words again, since a launcher left running starts the game without the new variable. An answer, or the next start, ends them; the game's stop cancels the wait. A run that never loads in never says them again.
  - **A failure**, such as a `user.cfg` that can't be written, is kept in `AddError` as an `AddFailure`, and is a `WARN` line in the log. An unexpected exception is kept the same way, and is an `ERROR` line with its type and the method that raised it (DATA-6). Either way the adding posts its result back from a `finally`, so that the setup never stays adding. The log has each change it made, with no path or value.
- **Answering**: the service has answered once the stream's call has, since the game started (`TelemetryConnection.Answered`); it no longer has at the game's stop.
- **The state** (`TelemetryStatus`): answering when the service has answered, whatever the check found, since 4.10 LIVE answers with the variable alone; else switched on when nothing is missing; else neither. Unknown while no folder is known.
- **A `user.cfg` that can't be read**, locked or with access denied, keeps the reason in `SetupCheck.Error`, and the check is not on. The window is told it is unreadable, not missing (`StatusShown.Telemetry`), so Game Telemetry and Status say that it can't be read, and neither they nor the tray offer "Switch on", since the adding reads the same file and would fail. Once a check reads it, it shows as its lines say.
- **What the build offers**, which Status shows beside the state (`StatusShown.Telemetry`): commands switched off while the check finds the actions' line missing, whatever the build; else not known until the service has listed its actions in this game run (`TelemetryActions.Count`, `docs/telemetry-signals.md`); else readings only for none, or readings and commands with their number. It never comes from a build number, so that a patch that adds or drops the actions shows as it is.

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

The app's client is its own, with no package (ADR 0004). The code is in `src/Backend/Mags.Game.Telemetry/`: `Grpc/` holds the gRPC layer, and `TelemetryClient`, `TelemetryPorts` and `TelemetryConnection` build on it.

- **The transport**: `GrpcClient` posts to `http://127.0.0.1:<port>/<service>/<method>` with HTTP/2 over plain TCP (`RequestVersionExact`), `content-type: application/grpc` and `te: trailers`. A request and each response carry gRPC's 5-byte prefix: a compression flag, always 0, and the length, big-endian (`GrpcFraming`). A compressed message, a body that ends inside a message, and a message over 4 MB are errors. The request is kept until its response has been read to the end, a stream's included. It is framed in one buffer and sent from it (`ReadOnlyMemoryContent`), and each method's path is a `Uri` made once (`TelemetryClient`), so that a call copies its request once and builds no path.
- **The answer**: the status is `grpc-status` in the trailers, or in the headers when the server sends no body, with `grpc-message` percent-decoded (`GrpcStatus`). A status other than OK, a missing one and an HTTP status other than 200 throw `GrpcException`. A server that is not there throws `HttpRequestException`. The connection waits at most 2 s.
- **The methods**: `TelemetryClient` calls `TelemetryStream` and `ListTriggerableActions` with empty requests, the latter only when the build's definitions have it, decoding its `actions` by field name. `TriggerGameAction` gets `action_name`, and `hold_ms` for a hold, each field found by name, and its reply's `status` is named by its enum value, without `TRIGGER_GAME_ACTION_STATUS_`. The reply's `message` is not read, so that none of the game's text reaches the log.
- **Answered** (`TelemetryConnection.Answered`) gives the build's schema and the port each time the stream answers.
- **The ports**: the last valid `grpc.client.server.port` in the channel's `user.cfg`, then 2942 (`TelemetryPorts`), read as "The Setup Check" reads a line.
- **Its life**: `Start(install)` runs it for one install, and `Stop()` ends it; `TelemetryRun` calls them ("The Run"). `Start` for the install that runs already keeps the run, and one for another install stops it first. It loads the build's definitions; without a stream in them it logs that once and does nothing more, and a later `Start` for the same install keeps that ended run, since the build has no stream for as long as it is installed. A run that failed outside a stream (the definitions not loading, or a fault in the connection's own code, logged as `ERROR`) has ended, and the next `Start` for the same install starts a new one, so that it starts again without a change of install. Otherwise it calls the stream on each port in turn, and the first that answers is used. While none answers, or after the stream ends or breaks off, it tries again every 5 s. A stream that ends at a fault (a refused or unreadable message, a status other than OK, or an exception in the code that takes a frame) ends only that stream (GAME-7). The wait after it doubles with each fault in a row, from 10 s up to 2 minutes (`FaultDelay`), and goes back to 5 s once a stream ends without a fault.
- **Its thread**: it runs off the dispatcher, and holds no state there. It hands each frame, with the build's schema, to `TelemetryFeed` ("The Feed" in `docs/telemetry-stream.md`), and says when a call that answered has ended (`StreamEnded`). A `StreamEnded` subscriber that throws is logged as `ERROR` by the exception's type (DATA-6), and the run goes on, as the game-state layer's subscriptions do.
- **The app's log** has each change and no value: the service not answering (once, until it answers), answering on a port, the first frame, and the end of the stream with the number of frames and the reason. A connection that breaks off is `INFO`, since it does when the game quits, about 2 s before the app reports its stop. A bad answer or a broken frame is `WARN`.

## The Run

`TelemetryRun` runs on the dispatcher, and starts and stops the connection so that the stream is read only while it is needed (`docs/brief.md` "Runs on Its Own").

- **It runs the stream** while the game runs (the install is known) and something needs it: a subscriber to a signal other than `game_status`, which the process gives, or to a reading, or a part that needs the service to answer once, for the list of actions or to show that it answers.
- **It stops the stream** when the game stops, at once, and when the last subscriber that needs it has gone, after `Linger` (5 s), so that a subscriber that is replaced does not stop and connect it again.
- **It looks again** at each change of the layer's subscriptions (`GameStateLayer.SubscriptionsChanged`), and whenever `Update()` is called. The app calls it when the game detection raises `Changed`, since that changes the install, and when the list of actions becomes known.
- **It starts a failed run again**: each look that finds the stream needed calls `Start`, and a run that failed has ended ("The Connection"), so the next change of the subscriptions or of the game's state starts it again.

## Personal Data

A frame holds the player's aUEC balance and their ship's instance ID, and the crew role and seat. In the 5.0 definitions it also holds the player's name, location, crime stat, tracked contract and shard. So, as with `Game.log` (`docs/brief.md` "Personal Data"):

- The app never writes a frame or a field's value to its own log.
- `telemetry-watch` prints values to the console only, and keeps nothing. A file it is redirected to is the player's and stays outside the repo.
- Tests use made-up frames, never ones recorded from a real session.
- The vitals are health data (`docs/security/player-data.md` "What Leaves the PC"), though they are the character's. A capture keeps them, and stays the player's, as it does for the balance. The summary's vitals describe the character's play, with no name or identifier, so a Claude session may read them to set the bands, as it reads the rest of the summary.
- No recording is committed: not the console's output, and not a capture, which holds the balance. A capture is never sent to an outside service. The summary of a session ("Summarising a Session" in `docs/telemetry-recording.md`) holds no balance, identifier, name or address, so a Claude session may read it, but it is not committed either.
