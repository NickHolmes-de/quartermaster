# The Overlay

The overlay as Phase 3 built it: its switch, its two modes, its panels and what each shows, typed questions, the readings, the report window, and the pipe's messages they use (`docs/brief.md` "The Overlay"). It says what the overlay does and why; the documents of its code say how (`docs/app.md`, `docs/app-pipe.md`, `docs/app-files.md`, `docs/voice.md`), and each section names the types that do its part.

Decided elsewhere, and not repeated here:

- **ADR 0043**: the overlay is a window of the UI process, which only the background app starts, and which shows what the app sends over the pipe and does nothing substantive itself.
- **`docs/app-measuring.md` "The UI Executable"**: the UI's targets beside the game: memory that does not grow once the overlay has settled, under 0.5 % of one core while nothing it shows changes, and a working set of at most 150 MB.
- **`docs/voice.md` "Loading Voice"**: each part of voice loaded once a run; the one part the player can switch off is the silent mode, `docs/voice.md` "The Silent Mode".
- **The scope's questions**: #165, a silent mode; #614, the derived readings and the report window stay in this milestone; #615, the interactive mode is a toggle, for now.
- **The requirements**, from the threats the overlay was scored against (`docs/security/threats-by-boundary.md` "B10"): GAME-14 (the overlay's windows and the game's process), GAME-23 (the watch of the front window), GAME-24 (the interactive mode), GAME-22 (text cleaned before it is shown), GAME-20 (the report window's activation), GAME-19 and DATA-27 (the hotkey), LOCAL-11 (the pipe takes no action to the game), LOCAL-14 (the UI's start), LOCAL-16 (the messages checked), LOCAL-17 (typed questions), DATA-19 (nothing said is written), and DATA-28 and DATA-29 (the history's bound and its test).

The examples here are made up.

## The Switch

One setting switches the whole overlay, so that a player who doesn't want it pays nothing for it. Its code: `docs/app.md` "The UI Executable" and "The Overlay's Hotkey", and `docs/app-pipe.md` "The Overlay".

- **The setting** is `overlay` in `settings.json`, off by default and not written then (`docs/app-files.md` "The Settings"). It is off by default, so that nothing is drawn over the game until the player asks for it, as the hotkey is none by default (GAME-19).
- **Where the player sets it**: the tray's "Overlay" item, with a check mark, and a switch on the settings window's General page, kept in step through the background app as "Start with Windows" is (`docs/app-pipe.md` "The Settings"). The tray's item switches the setting, in place of today's show and hide, which is held only while the app runs (`docs/app-pipe.md` "The Overlay"). One switch needs no page of its own; the panels are placed in the overlay itself ("Placing a Panel").
- **Off, it costs nothing**: the UI process doesn't run for the overlay, and the overlay's hotkey is not registered. The UI still runs while the settings window or the report window is open, since those are its own windows (ADR 0043).
- **On, the UI follows the game.** The background app starts the UI with `--overlay` as `GameDetection` finds the game, and sends it the game's process ID in an `overlayState` ("The Pipe's Messages"). As the game stops, it sends an `overlayState` with none, and the UI hides the overlay and ends, unless one of its windows is open (`OverlayFollower`). Switched on while the game runs, the overlay starts at once; switched off, it hides at once. So the overlay's process lives with the game's, and nothing of it runs between games. A UI that goes while the game runs with the switch on is started again, once until the game or the switch changes, so that one ending as the game started again follows the new run.
- **The hotkey is registered only while the switch is on**, and stays registered between games, so that an overlay switched off takes no key from the game or any other program, and another program can't take the key while the game is closed and leave the overlay without it at the next start. Switching on registers the combination the settings hold, checked as at the start (`docs/app.md` "The Overlay's Hotkey"); switching off lets it go, and the settings keep it.
- **Picking a hotkey while the switch is off**: the Key Bindings section's "Pick" stays offered, since a pick is checked by registering it. A combination picked then is registered, kept, and let go again at once, so that it is checked as any pick is and held for when the switch is on.
- **Setting Up's step** for the Overlay Hotkey is done once the settings hold a combination, registered now or not, since one is kept only after Windows took it; its line says what the app is without it: "no interactive mode".
- **A press of the hotkey** opens and closes the interactive mode ("The Modes"), through `overlayHotkeyPressed`, which the app sends only while the switch is on and the game runs.

## Being in Front

The overlay shows only while the game, or the overlay itself, is in front, so that it never draws over another window the player switched to, such as a browser on the same monitor. Its code: `ForegroundWatch` (`docs/app.md` "The UI Executable").

- **How the UI learns it**: through `SetWinEventHook` for `EVENT_SYSTEM_FOREGROUND` with `WINEVENT_OUTOFCONTEXT` (GAME-23), which loads nothing into any process. The hook is for every process, since one for the game's alone would say when it comes to the front but not when it leaves. The hook runs only while the overlay follows a game. At each event, and once as the hook is set with `GetForegroundWindow`, the UI compares the foreground window with the overlay's own windows by their handles, and asks `GetWindowThreadProcessId` for its process, which it compares with the game's process ID the background app sent. It reads nothing else of the foreground window, its title and program included, and logs nothing of it (GAME-23). No handle to the game's process is opened by the UI (GAME-14).
- **The game's window** is the foreground window whose process is the game's. Its monitor (`MonitorFromWindow`) is the monitor the panels are placed on ("Placing a Panel"), read again each time the game comes to the front, and its working area (`GetMonitorInfo`) read again as the displays change (Avalonia's `Screens.Changed`), since the UI has no window of its own that takes `WM_DISPLAYCHANGE`.
- **A hook that can't be set hides the overlay**, since without it the UI can't hide the overlay as another window comes to the front (GAME-14). The UI tries the hook again at each redraw, a press of the hotkey's included, and every 5 seconds, so that the overlay comes back without waiting for a reading to change. A press meanwhile opens nothing and says so in its `hotkeyOutcome` (`frontNotWatched`), which the app logs.
- **Shown** while the foreground window is the game's or one of the overlay's own; **hidden** at once otherwise. A panel that was fading when the game left goes on fading while hidden, so that it is not shown again stale.
- **Borderless windowed only**, as now (ADR 0043): over an exclusive-fullscreen game nothing shows, which the UI can't detect and doesn't try to.

## The Modes

Two modes: always on, whose panels only show, and interactive, whose panels the player can use. What bounds them:

- **The interactive mode is the one exception to GAME-14's click-through and focus** (GAME-24). The overlay takes the focus only on the player's press of the hotkey, never on its own, and gives it back as the hotkey closes the mode ("Interactive"); no other state of the overlay takes input. So it takes the mouse and the keyboard as any window the player switches to does, and the game loses its input as on Alt+Tab.
- **With the game's window, the overlay learns whether it is in front and on which monitor**, through a notification that loads nothing into the game's process and `GetForegroundWindow`, reading nothing else of it (GAME-23), **and makes it the foreground window again** as the hotkey closes the mode, if it still exists. Both are calls to Windows' window manager: nothing is drawn into the game's window, its frames or its process, and nothing is sent to it (GAME-1, GAME-2).
- **A typed question carries no action** ("Typed Questions"), so that the pipe still takes none to the game (LOCAL-11).
- **The mode's key is the overlay's hotkey**, so that the app reads no other key (DATA-27). A mode shown only while a key is held would need the key's release, and so a new reading of DATA-27; it is a toggle (#615).
- **What the overlay shows of an exchange is held in memory only** ("The History").
- **The same window takes input**, not a normal window such as the report window, since switching to one takes the focus from the game just as the mode does, so it adds no safety; it would also cover the game with a window that isn't transparent, and put the typed exchange away from the panels that show it. Nor a process of its own: the mode is the same window taking input, not a new boundary, and every window is the one UI process's (ADR 0043).

`OverlayFollower` owns the mode, `PanelWindow` and `BackdropWindow` draw it (`docs/app.md` "The UI Executable"), with each frame's switch and dragging ("Placing a Panel").

### Always On

- **Every panel's window lets every click through and never takes the focus**, as the placeholder's does (`docs/app.md` "The UI Executable"): `WS_EX_LAYERED`, `WS_EX_TRANSPARENT`, `WS_EX_NOACTIVATE` and `WS_EX_TOOLWINDOW`, shown without being activated.
- **It shows the panels the player chose** that hold something now ("The Panels"). A panel with nothing to show draws nothing, so that the overlay at rest is empty over the game.

### Interactive

- **Opened and closed by the overlay's hotkey**, a toggle (#615). The background app owns the hotkey (`docs/app.md` "The Overlay's Hotkey"), and on a press sends the UI an `overlayHotkeyPressed`. It registers the combination, so that no other program takes it, and reads a press through Raw Input as well, since the game blocks registered hotkeys while it has the focus; a press seen both ways counts once. The UI owns the mode, since only it knows whether the game is in front.
- **A press opens it only while the overlay is shown**, so while the game is in front. A press with the game not in front, or not running, does nothing (GAME-24).
- **Taking the focus**: a process may bring its window to the front only when Windows allows it. A press gives the background app that right, since it received the input: a `WM_HOTKEY` outside the game, and a press read through Raw Input while the game has the focus, as play showed. Before it sends the message it passes it with `AllowSetForegroundWindow` to the pipe's client (`GetNamedPipeClientProcessId`), only when it is a UI process the app started itself and still runs, held open by its launcher until it ends so that Windows can't give its ID to another process (`Launcher.PassTheFront`), and only while the switch is on and the game runs, never to another client (GAME-24). The UI then opens the mode only if the overlay is shown. The UI keeps the foreground window, the game's, takes the click-through and no-activate styles off its panels' windows, and activates the conversation panel's window with its field focused, so that the player can type at once (`PanelWindow.TakeTheFocus`).
- **A mode that can't take the front closes at once**, as when the UI outlived an earlier run of the background app with its window open and so was passed no right, or no screen is known for the backdrop, so that a backdrop never takes the clicks while the game keeps the keyboard. The press then does nothing the player sees.
- **Each press is logged at the step where it stopped**, with no detail of the game or the PC (DATA-5), so that a press that opened nothing in play says why: in the background app, the press dropped and why (the switch off, no UI connected, the game not seen running), or the foreground passed or not and why (the UI not started by this run of the app, or Windows' error code from `AllowSetForegroundWindow`); then, since the UI keeps no log, what the UI did, sent back as a `hotkeyOutcome` and logged by the app: the mode opened or closed, the press ignored as the overlay isn't shown, or the mode closed again at once as its backdrop didn't show or no window of the overlay took the front (`docs/app-pipe.md` "The Overlay").
- **The backdrop**: a window over the whole of the game's monitor, dimmed a little, under the panels, which are raised above it as it shows. It takes every click not on a panel, so that a click beside a panel never reaches the game, which would take the focus back with the mode still open. It never takes the focus itself (`WS_EX_NOACTIVATE`), so that a click on it leaves the focus with the panel that has it and doesn't raise it over the panels. It shows, at its top, the hotkey that closes the mode, by its name ("Alt+O closes"), so that the player always sees the way back.
- **What it shows**: every panel, framed with its title, whether or not it has something to show, the conversation and status panels among them ("The Panels"). Each panel that shows in the always-on mode, the status, voice and readings' panels, has a switch, labelled "Always on", for whether it shows there; one the player switched off has its view at 40 % opacity (`PanelWindow.DimmedOpacity`), so that it can be switched on again. Each can be dragged by its frame ("Placing a Panel").
- **Closing by the hotkey**: the UI hides the backdrop and the interactive panels, puts the always-on styles back, and makes the window it kept the foreground window again (`SetForegroundWindow`), if it still exists (GAME-24). It may, since its own window is in front at that moment.
- **Closing because another window took the front**, as on Alt+Tab or the Windows key: the mode closes, its styles go back, and the focus is left where the player put it, so that the overlay never pulls the game forward over a window the player chose. The overlay then hides, since the game is not in front ("Being in Front"). The game's own window counts as another once one of the overlay's windows has had the front, so that Alt+Tab back to the game closes the mode too, but the game still in front in the moment before the overlay's window is activated does not.
- **Closing as the game stops**, with the overlay, and **as the link to the background app ends**, since the overlay shows only while it is connected (GAME-24).
- **While it is open** the game takes no input, as on Alt+Tab, and the ship goes on as it was left.
- **No other key closes it.** Escape is the game's menu key, and a player who presses it out of habit would close a mode they meant to keep; the backdrop names the hotkey instead.

## The Panels

A panel is a block of the overlay with one job, drawn in a window of its own. Each panel kind is a case of a closed hierarchy in the UI (`OverlayPanel`), so that a new one fails the build until it has its view, its modes and its default place.

- **A window per panel**, not one window over the monitor holding them all, so that a change redraws only that panel's small surface, and a panel's place is its window's place (`OverlayPanel`, `PanelWindow`, `docs/app.md` "The UI Executable"). What a window each costs, measured as it was built, on the published UI shown over another window with the status panel: one panel window, a working set of 78.5 MB; six, 80.9 MB, about 0.5 MB each, with private bytes 28 MB higher, which the working set target does not judge. So a window each stays far inside the UI's 150 MB ("Its Memory and CPU"), and the panels keep a window each.
- **What a panel holds**: its kind, the modes it shows in, whether the player chose it for the always-on mode, and its place.
- **Which mode shows each**:

| Panel | Always on | Interactive | Shows in the always-on mode while |
|---|---|---|---|
| Voice | yes | yes | something was heard or said, until it fades ("The Voice Panel") |
| Hydrogen | yes | yes | there is a reading ("The Readings") |
| Trip fuel | yes | yes | there is a reading |
| Earnings | yes | yes | there is a figure |
| Status | only while the ledger can't be written | yes | the ledger can't be written ("The Status Panel") |
| Conversation | no | yes | never |

- **Chosen by the player**: each always-on panel can be switched off for the always-on mode from its frame in the interactive mode. All are chosen by default, since each shows only while it has something to say. The conversation and status panels always show in the interactive mode, since that is what the mode is for.
- **The notebook's and goals' panels** come in their own milestone, as panels of this system.
- **The text a panel shows from the game or the LLM is cleaned** (GAME-22): GAME-13's characters are replaced, through one function both executables reach in `src/Shared/` (`UnsafeCharacters.Replace` in `Mags.Protocol`), since the UI references nothing of the backend's (`docs/app-wiring.md` "The Projects").
- **The look**: the placeholder's dark, translucent background and Mags Dark's text colours, with no frame in the always-on mode, so that a panel reads as a note over the game and not as a window (`docs/app.md` "The UI Executable").
- **At rest a panel draws nothing**: no timer or animation runs while what it shows doesn't change, so that the UI's CPU target holds ("Its Memory and CPU"). The voice panel's sign and a fade run only while they are needed.

### Placing a Panel

- **A place is held relative to the game's monitor**, so that it survives a change of resolution or of monitor: the corner of the monitor nearest the panel (`topLeft`, `topRight`, `bottomLeft`, `bottomRight`), and the panel's distance from that corner as a share of the monitor's width and of its height. A panel placed against the right edge at 1920 pixels stays against it at 2560.
- **A panel is never off the monitor**: as it is placed, it is moved in until it lies wholly on the game's monitor, so that a smaller monitor can't hide one. One larger than the monitor is at its top-left corner (`PanelPlace`).
- **Moved by dragging** it in the interactive mode, by a left press anywhere on it but its switch, and on the conversation panel anywhere but its own view, so that its history scrolls and its field takes clicks. The window follows the pointer. A press that moves the panel less than 4 pixels each way is a click, which sends nothing, so that the panel keeps following its default place. A drag that ends without a release, as when the capture is lost or the mode closes, puts the panel back. As the drag ends, the UI works out the corner nearest the window's centre and the shares, each from 0 to 1 (`PanelPlace.Of`), and sends a `setPanel` with the panel's switch as the player last flipped it; the background app checks it (LOCAL-16), writes it and sends back the panels as it holds them, as for any setting (`docs/app-pipe.md` "The Settings"). A panel shows where the app says, never where it was dropped, so that a write that failed puts it back; one that could not be sent goes back at once. A flip of the switch sends a `setPanel` with the place the panel was last dropped at, so that a drop and a flip made before the app answers keep both.
- **The settings** hold `overlayPanels`, one entry for each panel the player moved or switched off: its `panel`, `shown`, `corner`, `x` and `y`. A panel with no entry is at its default place and chosen, and none is written until the player changes one, so that a later build can move a default (`docs/app-files.md` "The Settings").
- **The default places**, to be tried in play: the voice panel on the left, halfway down, below the status panel with room for its every line in the interactive mode at up to 150 % scaling; the readings in a column at the top right, hydrogen, then trip fuel, then earnings; the status panel at the top left, 24 pixels in on a 1920 by 1080 working area, where the placeholder was; the conversation panel in the middle.

## The Voice Panel

What the player said and what the app answered, as it happens, so that the player sees what was heard and never wonders whether the app works. In the silent mode it is where everything voice would say is shown (`docs/voice.md` "The Silent Mode"). Its code: `VoicePanel` over `VoicePanelModel` (`docs/app.md` "The UI Executable"), from what the background app sends (`docs/app-pipe.md` "The Overlay"), in both modes and in the silent mode.

- **The stages it shows**, each from the background app as it happens ("The Pipe's Messages"):
  - **Listening**, while a push-to-talk button is held: "Listening", with "chat muted" in private mode once the mute key went down, or "chat open" in shared mode, so that the player sees whether their chat hears them (`docs/voice-listening.md` "The Two Modes"). A private press whose mute key was refused shows "chat not muted".
  - **Heard**: the text recognised, with the model's noise markers taken out, before it is matched (`docs/voice-commands.md` "Matching"), in quotation marks and a muted italic, so that what the player said reads apart from what answered it.
  - **A command carried out**: each command of the utterance sent, by its phrase as the table names it, with the tone's mark ("✓ Deploy landing gear"). One not sent shows its clip's words ("The game needs the focus.").
  - **Waiting for the answer**: a sign, from the utterance's hand-over to the LLM until the first sentence comes or the exchange ends, so that a wait of seconds is never silent. It is the one moving thing the panel draws, and runs only while the exchange runs: three dots that step every 0.4 seconds (`VoicePanelModel.SignStep`) rather than an animation, which would redraw every frame. Measured on the published UI with a fake background app, the sign costs about 1 % of one core while it steps.
  - **Each sentence as it is spoken**, as the speaker starts it, so that the text keeps in step with the speech. A sentence dropped because its exchange ended is never shown (`docs/voice-callouts.md` "The Rules").
  - **A clip's words**: every clip of `docs/voice-callouts.md` "What the Player Hears", as its words, as it plays.
  - **A callout**, as its words, as it plays ("Hydrogen for ten minutes at this burn.").
  - **A debrief**, sentence by sentence, as it is spoken.
  - **An exchange ended without an answer** shows its clip's words, "No answer came.", as it plays.
- **What it holds**: the last utterance and what answered it, and below it the callout or debrief that followed, at most the last 6 lines (`VoicePanelModel.MostLines`), the oldest dropped first, so that it stays small over the game. A new press clears it, since the player has moved on, and starts with "Listening".
- **It appears** when a stage comes, unless it has nothing to show, as after a press that brought nothing, when it hides at once; and it **fades** 6 seconds after the last line finished speaking, which the app says by the stage `speaking` and its end, or, in the silent mode, 6 seconds after the line's reading time ended ("The Silent Mode" in `docs/voice.md`), so that a line stays as long either way. It doesn't fade while a button is held, the sign shows, or a sentence is being spoken. The fade takes half a second, and the panel comes back at once. Once faded its window is hidden, so that it draws nothing at rest: measured as above, the UI took 0.2 % of one core with the status panel shown and the voice panel faded, under the UI's 0.5 % ("Its Memory and CPU"). The timings are tried in play and changed here as they are.
- **In the interactive mode** it shows whole, without fading, so that it can be placed.
- **Nothing is written** (DATA-19, "The History"): the stages cross the pipe and are held in memory only, and neither process logs them (DATA-5, DATA-20).

## The Conversation Panel and Typed Questions

A lasting record of what was said, to scroll back through, and a field to type a question, in the interactive mode only. Its code: the history (`ConversationHistory`) and typed questions in the background app (`docs/app-pipe.md` "The Overlay", `docs/voice-llm.md` "When It Is Called"), and the panel, `ConversationPanel` over `ConversationPanelModel`, in the UI (`docs/app.md` "The UI Executable").

### The Panel

- **The history above, the field below**, 480 pixels wide, with the line that says each question stands alone under the field. The history scrolls, at most 360 pixels high, and keeps to its end as lines come, so that the newest is always in view.
- **Each line** has its time of day (`20:05`) beside its text. What the player said or typed is in quotation marks and a muted italic, and a command sent has the tone's mark, as on the voice panel. Each line's text is cleaned as it is shown (GAME-22).
- **It holds the history the app sent** as the mode opened, then each line added after, skipping one it already holds by its `id`, since a line can come just before the history that holds it. It holds at most the history's 200 lines, and empties as the link goes.
- **The field takes the focus** as the mode opens ("Interactive"). Enter sends a question trimmed and clears the field; an empty one sends nothing. One that can't be sent, as when the link goes just then, is put back in the field unless the player has typed since, so that it is never lost unseen. The field holds at most 500 characters, cut short of a pair of surrogates the bound would split.

### The History

- **Held in the background app**, in memory only, so that it lasts while the UI comes and goes with the game, and is gone when the app exits. Nothing of it is written to a file or a log by either process (DATA-19), since keeping it would make it personal data that outlives a version, which would be a decision of its own. It is held whether or not the overlay is on, and sent only to a UI connected with it on.
- **What it holds**: every line the voice panel shows but the passing stages (listening and waiting): what was heard or typed, the commands sent, the answers, the clips' words, the callouts and the debriefs, each with its kind and the local time of day it was said. So a line the player missed while looking away is there to read back.
- **Its bound** (DATA-28): at most 200 lines, and the oldest dropped until the whole history, written as the `conversation` message it would be sent as, is at most 56 KiB, so that the memory it takes stays flat however long the app runs, and the whole history fits one pipe message under its 64 KiB bound however its text is escaped (`docs/app-pipe.md` "The Messages"). The bound is on the JSON as written, not on the text, since the protocol's JSON writes an apostrophe or a character outside ASCII as a six-byte escape. A line longer than 2,000 characters is cut there, as no answer or debrief comes near it.
- **Sent to the UI** whole as the conversation panel opens (`listConversation`, answered by `conversation`, with none while the overlay is off), and line by line after that as each is added (`conversationLine`), so that an open panel follows the voice panel without asking again.

### Typed Questions

- **The field** sends its text on Enter (`askTyped`), at most 500 characters, which the field holds to and the app checks, refusing a longer one, an empty one and one sent while the overlay is off, with a line in the log that says why and holds no word of it (LOCAL-17). The field clears as it sends. The question is added to the history as a `typed` line, trimmed.
- **A typed question is an exchange without actions** (LOCAL-17): the LLM is offered `query` and `ship_build` but not `game_action`, and the text is matched against no fixed phrase, the app's own phrases and the confirmations included, so that the pipe takes no command that acts in the game (LOCAL-11). A player whose hands are on the keyboard has the game's own keys for an action, so a typed action would fail the test for a feature (`docs/brief.md` "The Test for a Feature"); letting it carry one behind LOCAL-10's authentication would turn the pipe into a channel that acts in the game, for an action the player's hands can already make. It goes to the service with the allow-list's fields alone, as a spoken question does (`docs/voice-llm-allow-list.md` "The Allow-List").
- **It counts against the hourly bound** of 60 exchanges, as a spoken one does (CLOUD-7, `docs/voice-llm-checking.md` "The Limits"), so that typing can't spend more than speaking.
- **It ends as a spoken exchange ends**: at a press of push-to-talk, at a spoken utterance, at the next typed question, and at the shutdown (`docs/voice-llm.md` "One Exchange"). Closing the interactive mode doesn't end it: its answer still lands in the history.
- **The answer goes to the speaker, as a spoken question's does**: it is spoken, and each sentence is added to the history as an `answer` line as it starts, or in the silent mode only shown, each for its reading time (`docs/voice.md` "The Silent Mode"). So a typed answer behaves as every other answer does, with no switch of its own, and queues with the callouts and debriefs as a spoken one does (`docs/voice-speaking.md`). A sentence that comes after the exchange ended is dropped. While it is on its way, the voice panel's stage is `waiting`, as for a spoken question.
- **Without a key, or past the hourly bound**, the speaker says the clip, and its words ("No key for answers.", "Answers are paused for now.") are a line of the history.
- **The LLM keeps nothing between exchanges** (DATA-19, `docs/voice-llm.md` "When It Is Called"), though the panel looks like a chat. So a muted line under the field says so in the UI's words: "Each question stands alone. Mags doesn't remember earlier ones." Without it, a player would type "and last month?" and get a wrong answer.
- **Typed text is never logged**: the log names a typed exchange as it names a spoken one, by its ending and counts alone (`docs/voice.md` "The App's Log").

## The Status Panel

What the settings window's Status page shows, in the interactive mode, so that the player sees the app's state without leaving the game.

Its code: `StatusPanel` over `StatusPanelModel` (`docs/app.md` "The UI Executable").

- **Its lines**, in the interactive mode, from the messages the Status page reads already (`appState`, `telemetryState`, `voiceState`), in the page's same words, which both take from one place (`StatusWords`), so that the two never say it apart: the game and its build, telemetry, what the build offers, voice with its notes, and the ledger, each under its name. The game's channel and build are cleaned (GAME-22). The link to the background app is not a line: the overlay shows only while it is connected. Nor are the steps left: the settings window is where they are done.
- **No actions**: "Switch on", "Try voice again" and the steps stay on the settings window and the tray, so that the overlay's mode is for reading and asking, and an action never starts from a window over the game (ADR 0052).
- **The app's state is its first line**: the placeholder's one reading ("Recording · LIVE") moved here, since in the always-on mode it would repeat what is true whenever the overlay shows at all.
- **In the always-on mode only while the ledger can't be written**, so that the one problem that costs the player their record is seen over the game, with its first line alone (`StatusPanelModel.LedgerProblem`, `StatusPanelModel.Whole`).

## The Readings

The derived readings (`docs/brief.md` "Derived Readings") as panels. Each passes the test for a feature (`docs/brief.md` "The Test for a Feature") or is not shown. Each is worked out in the background app, where its sources are, and sent to the UI only when its shown value changes, so that the UI only draws (ADR 0043) and does nothing while nothing changes ("Its Memory and CPU"). Each is sent only while a UI is connected with the overlay on, and as a UI connects with its value now, none included, since the UI starts afresh with each game. Its code: `OverlayReadings` and `EarningsWatch` in the background app (`docs/app-pipe.md` "The Overlay"), and `HydrogenPanel`, `TripFuelPanel` and `EarningsPanel` over their models in the UI. In the interactive mode each shows whole, and says so when it has no reading.

### Which Pass the Test

| Reading | The test | Shown |
|---|---|---|
| Minutes of hydrogen left at this burn | Passes: the HUD shows the tank's share, not how long it lasts at this burn (`docs/voice-callouts.md` "Hydrogen at This Burn") | Yes, the hydrogen panel |
| The fuel the next leg usually takes, against the tank | Passes: the game shows no trip's usual fuel (`docs/voice-callouts.md` "Fuel for the Trip") | Yes, the trip fuel panel |
| This session's aUEC per hour | Passes: the game shows the balance, never a rate | Yes, the earnings panel |
| The current run's costs so far | Passes: the game shows no run | Yes, the earnings panel |
| The last run's result | Passes: the game shows no run's profit | Yes, the earnings panel |
| Seconds of boost left | Fails: the HUD's boost bar shows the reserve where the eyes are, and in the few seconds a boost lasts a number elsewhere is a glance away | No, and dropped from the brief's readings |

### Hydrogen

- **The reading** is `HydrogenEndurance`'s, the one the callout speaks (`docs/voice-callouts.md` "Hydrogen at This Burn"), shown as whole minutes ("Hydrogen: 23 min at this burn"), and below 2 minutes as "under 2 min".
- **Shown only while** it has a reading: seated as `PILOT`, not landed, with a fall measured. So at a steady, slow burn, which has no reading, the panel shows nothing, as the callout says nothing.
- **Sent** when its whole minutes change, at most once every 5 seconds, since a minute's figure moves slowly and each send redraws the panel; and at once as it turns known or unknown, so that a reading is never shown after it is gone, as after a landing.

### Trip Fuel

- **The reading** is `TripFuelCheck`'s, the one the trip's callout checks (`docs/voice-callouts.md` "Fuel for the Trip"): for each kind of fuel with a reading now, the usual share of the tank the leg takes and what is left after it, and what is left after the leg that used the most. "Trip hydrogen: usually 18 % of the tank, 41 % left after (most 26 %, 33 % left)", each kind a line of its own (`TripFuelPanelModel.Line`).
- **A word, not only a figure**, where the callout would speak: "Not enough" or "Tight", above the kind's line in `Danger`'s colour, so that the warning reads at a glance. A share left below 0 reads "runs dry".
- **Shown while** the callout's conditions hold, seated as `PILOT` at a named stop with a quantum target set and a route of three legs or more in this ship, until the target is cleared at the arrival, set again, or the player leaves the pilot's seat or the ship. A target set again ends it even when it is the same destination, since the player may have moved; its own check shows it again if the route has a usual leg. The jump's start is not logged (`docs/game-log-travel.md` "Quantum Travel"), so the reading lasts through the jump.
- **Sent** as the check is worked out, once a target, and with none when it ends. A check that comes once its target is no longer set is dropped.

### Earnings

One panel of up to three lines, each shown only when it has a figure. Its code: `EarningsWatch` and `LedgerEarnings` in the background app (`docs/app-pipe.md` "The Overlay", `docs/ledger-measures.md` "This Session's Earnings"), and `EarningsPanel` over `EarningsPanelModel` in the UI.

- **This session's aUEC per hour**: the session's watched entries so far, all but the spending kept apart (`docs/ledger-runs.md` "Kept Apart"), over its time in the universe so far, less the gaps while the app was not watching. Shown from 15 minutes into the session, so that one early sale doesn't show as a wild rate. Rounded to 100 aUEC an hour, and sent when the rounded figure changes, which the passing time does alone. "This session: 61,300 aUEC an hour."
- **The current run's costs so far**: the open run's activity, its costs so far and its age, as the report shows an open run (`docs/ledger-runs.md` "How a Run Is Made"). Only a run with an entry in this session; with more than one, the one started last. "Trading: 12,400 aUEC spent, 25 min", and past an hour "2 h 15 min".
- **The last run's result**: the activity and the profit of the last run closed in this session, until the next closes. "Last run, mining: 48,200 aUEC profit."
- **A figure below 0** is a positive figure with its word, "loss" or "down", as the views give it (`docs/crew-member-query.md` "The Views"), so that a sign is never missed: the pipe carries the signed figure, and the UI words it (`EarningsPanelModel.LinesOf`).
- **Computed** from the ledger's derivation (`LedgerEarnings.Now`, `docs/ledger-measures.md` "This Session's Earnings"), off the dispatcher, as the debriefs read it, at each change of the balance and once a minute, since the rate and the open run's age move with time alone, and **sent** when any line's shown value changes. It is worked out only while a UI is connected with the overlay on and the game runs, so that the ledger is read for nobody otherwise.

## The Report Window

A normal window of the UI process, read away from play, in place of `mags report` in a terminal and of `mags label`'s typed answers (`docs/brief.md` "The Overlay" and "Phases"). It takes all input, the labels included, where the overlay takes none outside its interactive mode ("The Modes"). It works with the overlay switched off, so that the overlay can be turned off at once without losing the report (#32). Its code: `ReportWindow` over `ReportModel` and `UnplacedPageModel` in the UI, and `ReportAsks`, `ReportPages` and `UnplacedAsks` in the background app.

- **Opened** by the tray's "Report": a connected UI is sent `showReport`, and otherwise the UI is started with `--report`, which opens the report window in place of the settings window (`docs/app.md` "The UI Executable"), and sent `showReport` as it connects, since a UI already running but not connected opens its settings window for that second start. It is a window like the settings window, with a frame, in the taskbar, and takes the focus as any window does, since the player clicked the tray to open it. It is activated only by that click, never as the game has the focus (GAME-20). `mags report` stays, for the developer.
- **Its pages**, listed beside the page shown: Earnings (aUEC per hour by activity, ship, faction and difficulty, with the spread, and the runs behind the figures), Running costs (by ship and kind, with the hours flown), Losses (by ship), and Fuel between stops (by ship and route, the unnamed legs and the spoiled ones), each with the rows `mags report` prints (`ReportWriter`'s, `docs/ledger-measures.md`), and the unplaced entries. A table's columns are each as wide as their widest cell, and a column empty in every row is left out, as the console leaves it out. A wide table scrolls sideways.
- **One period at a time**: all time or one month, picked in a list above the pages, so that a message stays under the pipe's bound. The months are those with a run, a running cost or a loss, newest first. The window asks for the period picked (`askReport`) as it opens, as the player picks another, and as the link comes back while it is open; the app checks the period is all time or a month as `yyyy-MM` (LOCAL-16), and answers with the months (`reportPeriods`) and one message for each page (`reportPage`), worked out off the dispatcher from `LedgerMeasures.Report` and `LedgerLegs.Report` over the ledger's records, as the debriefs read them, one at a time, the latest asked for meanwhile following it. A period picked while the link is down is kept, and asked for as it comes back. Each page waits, saying so, until its own period's answer comes, so that a page never shows one period's figures under another's name; a late answer for a period left behind is dropped. A month no longer offered gives way to all time.
- **What belongs to no month** is on the all-time Earnings page alone: the open runs, the running costs outside runs, the totals kept apart, the changes made while the app was not recording, the labels that match no entry, and how many entries wait for a label. The fuel between stops is over all time on every period's page, and says so on a month's, since its figures are not kept by month.
- **A page that would pass the bound is cut** at its last rows, across its tables in order, to the most that fit, found by halving, so that a long page is written out a few times and not once for each row (`ReportPages.Fit`); the window says how many rows were left out, and that a month shows fewer.
- **Labelling the unplaced entries**: the last page, over no period, lists each kind of entry the rules can't place, the one with the most first, with its entries and the question `mags label` asks and its answers as buttons, then the running costs of unknown kind by stop, each charge with "Fuel", "Ammunition" and "Repair" (`docs/ledger-runs.md` "The Question"). A kind of more than one entry has the box "These are not all one thing", which gives each entry its own answers in place of the kind's, and stays ticked for the kind through the lists that follow. The window asks for the list (`listUnplaced`) as it opens, as the link comes back, and as "Label entries" brings it forward. An answer is sent (`setLabel`, with the listing's number, the ID and the choice), and the page's answers are off until the list comes again, so that no second answer names a list since replaced. The background app checks it against the last list it sent: the listing, the ID and a choice offered for it (LOCAL-16); writes the label as a later record (DATA-10, `docs/ledger-runs.md` "A Label"), appended to the ledger's file as `mags label` appends it; then sends the list again, as it does after a refusal or a label it could not write, so that the page never waits for good; the window asks for the report's period again, since a label may place entries its pages show. An answer taken closes its list, so that a second answer to it is refused. A list over the bound is cut at its last entries and says how many it left out, and a kind cut short says how many more it has, since an answer for the kind labels them too. The tray's "Label entries" opens the window at this page. `mags label` stays, for the developer.
- **The names in it are cleaned** (GAME-22), as the overlay's are: factions, stops and ships come from the game. The app cleans each cell as the console does (`ConsoleText.Clean`), and the window cleans every cell, title and note again (`UnsafeCharacters.Replace`), so that it trusts nothing from the pipe.

## The Pipe's Messages

The pipe's messages the overlay and the report window use, by direction, in short; each is described in full in `docs/app-pipe.md` "The Messages". No message carries an action to the game (LOCAL-11).

**From the app:**

- **`overlayState`**, changed: whether the switch is `on`, and the game's `processId` while it runs and the switch is on, or null. It replaces `shown`, since the UI works out from the two and the foreground window whether the overlay shows.
- **`overlayHotkeyPressed`**, with nothing more: a press of the hotkey, for the interactive mode.
- **`panels`**: each panel's entry as the settings hold it (`panel`, `shown`, `corner`, `x`, `y`), sent as a UI connects and after each `setPanel`.
- **`voiceStage`**: the voice panel's passing stage: `listening` with the `mode` and `chatMuted` (`muted`, `open` or `notMuted`), `waiting`, `speaking`, or `idle`.
- **`conversationLine`**: a line added to the history, with its `id`, `kind` (`heard`, `typed`, `sent`, `answer`, `clip`, `callout`, `debrief`), its `time` of day and its `text`, sent as it is spoken or shown. The voice panel and the conversation panel both read it.
- **`conversation`**: the whole history, the lines as above, in answer to `listConversation`.
- **`hydrogenReading`**: the `minutes`, or null.
- **`tripFuelReading`**: each kind's `kind`, `legs`, `usualShare`, `leftAfterUsual`, `mostShare`, `leftAfterMost` and `verdict` (`enough`, `tight` or `notEnough`), or null.
- **`earningsReading`**: the session's `ratePerHour`, the open run's `activity`, `spent` and `minutes`, and the last run's `activity` and `profit`, each or null.
- **`showReport`**, with `unplaced`: the tray's "Report", or "Label entries" at the unplaced entries' page, for a connected UI.
- **`reportPeriods`**: the `months` offered, as `yyyy-MM`, newest first.
- **`reportPage`**: the `period`, the `page` (`earnings`, `runningCosts`, `losses` or `fuel`), its `notes`, its `tables`, each with its `title` and its `rows` of cells, and the `rowsLeftOut`.
- **`unplacedEntries`**: the `listing`'s number, the `kinds`, each with its `id`, whether it is a `credit`, its `words`, its `count` and its `entries`, each with its `id` and `text`, the `stops`, each with its `words` and its `charges`, and the `leftOut`.

**From the UI:**

- **`setOverlay`**, with `on`, from the General page's switch.
- **`hotkeyOutcome`**, with the `outcome` of a press of the hotkey, for the app's log ("Interactive").
- **`setPanel`**, with a panel's `panel`, `shown`, `corner`, `x` and `y`.
- **`listConversation`**, with nothing more.
- **`askTyped`**, with the `text`, at most 500 characters.
- **`setSilentMode`**, with `on` (`docs/voice.md` "The Silent Mode").
- **`askReport`**, with the `period`: `all` or a month as `yyyy-MM`.
- **`listUnplaced`**, with nothing more.
- **`setLabel`**, with the `listing`, the `id` of the kind, entry or charge, and the `choice` (`contractEarning` to `spendingApart`, `LabelChoice`), so that no text crosses for an answer.

- **The bound holds for each**: the history is bounded by its `conversation` message's size, and a report page is cut to fit.
- **The outbox holds 32** (`PipeServer.OutboxLength`, "The Messages" in `docs/app-pipe.md`), so that a message added to the burst needs no count of its own. The burst as a UI connects is 12 messages, `panels` among them, and 14 with an action running; the three readings bring it to 17. A typed answer's sentences come as fast as they are checked, at most three, and the report window's pages come together as it asks for a period. 32 still bounds what a client that reads nothing can hold.

## Its Memory and CPU

- **The UI's targets**, with the overlay shown beside the game, and their reasons, are in `docs/app-measuring.md` "The UI Executable", measured with `scripts/measure.ps1 -Ui`. Every reading the overlay shows is measured against them, and one that changes says what it costs when it is added. The panels' windows, the history's copy and the report window are inside the 150 MB. The step as the overlay first draws over the game (#564) is outside the growth rule's warm-up.
- **The background app's** history is bounded at 200 lines and 56 KiB as sent, and the readings are worked out from what it already holds, so its own targets are unchanged.
- **The silent mode** saves about 510 MB of the background app's working set from the next start (`docs/voice.md` "The Silent Mode").
