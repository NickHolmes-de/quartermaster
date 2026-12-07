# The Pipe to the UI

The part of the background app (`docs/app.md`) that the UI process talks to: one named pipe, its messages and its handshake (ADR 0043). The UI process holds the settings window, the report window and the overlay. It sends the app each change and action, and the app sends back what a window shows. Its requirements are LOCAL-11 in `docs/security/local-endpoints.md`. The protocol is `Mags.Protocol`, in `src/Shared/`, which both executables reference, so that the UI shares it without reaching the backend's code (`docs/app-wiring.md` "The Projects"). The server is `Mags.Core`'s `Pipe/PipeServer`, since it writes the app's log.

## The Pipe

- **Its name is `Mags.BackgroundApp`**, the same in every Windows session (`Contract.PipeName`, ADR 0048), since nobody plays in two sessions on one PC at once, and a session's number in the name would protect nothing: what protects the pipe is the next two points. With a second session's app running at once, the one that starts second finds the name taken and runs without the pipe, and its UI finds the first session's: another account's is refused, and the same account's is reached, so that the UI shows the first session's app, a case the app does not support.
- **The names both executables share are in `Contract`** (`Mags.Protocol`): the pipe's, the UI's single instance (`UiMutexName`) and its overlay argument (`OverlayArgument`), so that each is written once.
- **Only the player's account can open it**: it is created with `PipeOptions.CurrentUserOnly`, whose access list admits only the account the app runs as. A client opens it with the same option, so that it refuses a pipe another account made.
- **It is the first instance of its name** (`PipeOptions.FirstPipeInstance`), with one instance, so that a second server of the name can't be created and another process can't stand in for the app. If a pipe of the name exists when the app starts, the app logs it and runs without the pipe, so that the recording never depends on the UI.
- **One client at a time.** The one instance serves a client until it goes, then waits for the next. A client that has made the handshake may hold the connection for as long as it likes, since the UI holds it while a window is open. So another process running as the player could keep the UI out: T33 accepts that, since such a process can already write the settings file.
- **It starts as the app runs** (`BackgroundApp.RunAsync`, once the loops run), and **is closed in the shutdown's first step**, before the ledger's sources, so that the UI asks for nothing once the app has begun to stop (`docs/app.md` "Shutting Down").
- **It is never a port**: no web page can reach a named pipe.

## The Messages

- **A frame** is the message's length, 4 bytes little-endian, then that many bytes of UTF-8 JSON (`PipeFraming`).
- **The bound**: a length above 0 and at most 64 KiB (`PipeFraming.MaxLength`). A length outside it is refused before anything is allocated for it, so that a client can't make the app allocate without limit. A message over the bound is never sent either.
- **The JSON** goes through a source-generated `JsonSerializerContext` (`PipeJsonContext`), so that no reflection is needed under NativeAOT. A message is a case of `PipeMessage`, named by its `type`, so that a case a build does not know is refused rather than misread.
- **The cases so far**: `hello`, with the protocol's `version`, and `refused`, with the `reason`; from the app, `settings`, the settings a window shows (`SettingsState`, now `callouts` alone), `appState`, what the app is doing (`AppState`: `activity` `waiting`, `recording` or `ledgerProblem`, and the game's `channel` while recording), `overlay`, whether the overlay is `shown` (`OverlayState`), and `closeUi`, with nothing more, which asks the UI to close its windows and end before an update is applied (`CloseUi`, `docs/app-install.md` "Updates"); and from the UI, `setCallouts`, with `on` (`SetCallouts`). The other settings, readings and actions are added by the tasks that need them, each raising the version.
- **The app's messages go out through `PipeServer.Send`**, called on the dispatcher, which never waits on the pipe: the message goes into the connection's outbox, and the connection's own writer writes the outbox in order, so that two frames never interleave. A message sent while no client is connected is dropped. The outbox holds at most 16 messages (`PipeServer.OutboxLength`): a client that reads none of them while more are sent is dropped and logged, so that the outbox can't grow without limit. As a client goes, its outbox takes no more, what it holds is written first, for up to 1 second, and a refusal only after it.

## The Handshake

- **Each side's first message is a `hello`** with the protocol's version (`PipeFraming.Version`, now 4). The two executables of an install come from one package, so the check is a safeguard that never refuses an installed copy, and turns away only a UI and an app from different builds, as one run from `artifacts/publish/` beside an installed one.
- **The client speaks first.** The app answers a `hello` of its own version with its own `hello`, and the connection is open.
- **The UI's side is a `PipeClient`**, an instance holding the pipe's name and its two waits, which a test may shorten. Its `ConnectAsync` opens the pipe with `PipeOptions.CurrentUserOnly`, waiting up to 1 second for it (`PipeClient.ConnectWait`), sends its `hello`, and waits up to 5 seconds for the answer (`PipeClient.AnswerWait`). It ends in one of three outcomes (`PipeHandshake`): **opened**, with the connection, after a `hello` of its own version; **refused**, with the reason, after a `refused`, a `hello` of another version, a first message that is no `hello`, a message that breaks the protocol, or a pipe another account made; **unreached** when there is no pipe, its one connection is held, it closed without an answer, or no answer came in time, each of which may pass, so the UI tries again ("The UI Executable" in `docs/app.md`).
- **A connection is closed with a `refused` and its reason** when the client's version differs, when its first message is no `hello`, when it sends no `hello` within 5 seconds (`PipeServer.HelloWait`), so that a silent client can't hold the one connection, or when a message breaks the protocol: a length outside the bound or JSON that is no message. The app then gives the client 1 second to read the reason and close before it closes its own end, so that the reason is not discarded unread. So a UI and a background app from different builds refuse each other clearly.

## On the Dispatcher

- **Every event is posted to the dispatcher**: a client connected after its `hello`, each message it sends after that, and its going (`PipeServer.Connected`, `Received`, `Disconnected`). So state stays on the dispatcher (`docs/app.md` "The Tray Icon").
- **One message at a time**: the next message is read only once the dispatcher has handled the last, so that a client that sends faster than the app handles waits on its own write, and can't make the dispatcher's queue grow without limit.
- **A failure of the pipe itself** is logged where it happens, and the app goes on without the pipe.
- **They are posted through `PostUnlessStopped`**, so that a message that arrives during the shutdown does nothing.
- **A message the app does not act on** is logged at debug by its type alone.

## The Settings

The background app is the only writer of the settings (ADR 0043). The window shows what was written, never what was asked.

- **As a client connects**, the app sends it a `settings` with the settings as it holds them, then an `appState` and an `overlay` ("The Overlay").
- **A `setCallouts`** is applied on the dispatcher as the tray's "Callouts" is: written with `SettingsStore.Update`, then taken up by the callouts at once, with no restart. The app then sends a `settings` of what it holds, even when the write failed, so that a switch the app could not keep goes back in the window. One that asks for what the app already holds, as one that raced a change from the tray, is answered without a write. The tray's "Callouts" flips the value as the file holds it.
- **A change from the tray**, or one read from the file as voice loads (`docs/voice.md` "Loading Voice"), sends a `settings` too, so that an open window and the tray never disagree.
- **In the window** (`StatusModel`), the switch can be used only once the app's `settings` has come since the window last connected. A flip sends `setCallouts` (`BackgroundLink.SendAsync`) and leaves the switch where the player put it until the answer comes. A flip that reaches the link once the app has gone, before the window has disabled the switch, is put back.

## The Overlay

The background app holds whether the overlay is shown, as it holds the settings, and the UI shows it as the app says. It is not a setting: it is not written, and the overlay is hidden at each start. The overlay's placeholder shows one reading, the app's state (`docs/app.md` "The UI Executable").

- **The app's state** is what the tray's first line says (`AppStatus`, `docs/app.md` "Its States"), sent as an `appState` once a client connects and then each time the tooltip is worked out with a different state (`BackgroundApp.ShowState`), so that the overlay follows the tray. It holds the game's channel and no value from the ledger.
- **The tray's "Overlay"** switches it, with a check mark. With a UI connected, the app sends an `overlay` of the new state. With none connected, a click shows it: the app holds it as shown and starts the UI executable with `--overlay` (`Launcher.OpenUi`), which shows the overlay once the `overlay` it is sent as it connects says so, and ends if that says it is hidden. An executable that can't be started is logged, and the overlay is held as hidden.
- **A check mark with no UI connected**, as when the UI started for it never connected, is shown again by the next click rather than hidden, so that one click brings the overlay back.
- **A UI that goes** takes its overlay with it: the app holds it as hidden, so that the check mark never shows an overlay no process draws. The one exception is a UI that goes as the player shows the overlay, after hiding it ended the UI: the show was sent to a UI that was ending, so the app starts the UI again for it, once for that click.
- **The UI asks for nothing**: the overlay is the app's alone to switch, so that a UI started for it can't undo a click that came before it connected.

## What Is Logged

- A client connected, a client gone, a client dropped for reading nothing, and each refusal with the protocol's own reason.
- **Nothing from a message but a refused client's protocol version**, a number: no other value a message carries is logged or sent back in a reason, since a message may hold the player's settings or what the ledger and the game showed (`docs/brief.md` "Personal Data").
