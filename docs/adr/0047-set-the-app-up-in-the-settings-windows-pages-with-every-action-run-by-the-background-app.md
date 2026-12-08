# Set the App Up in the Settings Window's Pages, With Every Action Run by the Background App

## Status

Accepted, 2026-12-07. Its "a case of `PipeMessage`" point is superseded by 0049, and its "The pages and their order" and "The walk" points by 0050.

## Context

The milestone The Settings puts the app's configuration in windows of its own, in place of the console commands for a player. It is achieved when the developer sets a fresh install up without a console command. ADR 0043 set its frame: the windows are in the UI executable, which only the background app starts and which does nothing substantive itself; the background app is the only writer of the settings and runs the actions; and the Anthropic key goes straight to Credential Manager, never over the pipe. ADR 0043 and ADR 0045 both left the console commands' home to this milestone, and ADR 0043 left which process reads Raw Input to pick a push-to-talk button. #325 set out the pages: the downloads, the buttons, the mute key, the key, the store of places, the phrases without a key, and the overlay's hotkey.

What bounds the design:

- **The pipe** (`docs/app-pipe.md`): one client at a time, frames of at most 64 KiB, an outbox of 16 messages per connection, after which a client that reads nothing is dropped, and every message handled one at a time on the dispatcher. The protocol's version is checked at the handshake, and both executables come from one package.
- **The UI runs only while a window or the overlay is shown** (`docs/app.md` "The UI Executable"), and references only `src/Shared/` (ADR 0011, `scripts/check.ps1`).
- **Raw Input is registered once per process for each kind of device**: a second window of the same process that registers the keyboard takes its input from the first. The background app's push-to-talk reader holds that registration while voice runs (`docs/voice-listening.md` "Reading the Button").
- **Voice loads once as the app starts** (ADR 0030). "Try voice again" loads push-to-talk's model later, but the speaker checks its files once, at the start, so clips made and the speaking voice's files placed while the app runs take effect at its next start (#401).
- **The store of places' update runs in a short-lived process**, so that the archive code never sits in the background app (`docs/app-commands.md`, ADR 0018). It takes about 3 seconds, writes its file whole through a temporary file, and the running app reads a replaced file again (`docs/universe-store.md`).
- **Downloads are shown with each one's size and host before the player's consent** (ADR 0016, CLOUD-12).
- **Nothing touches the game's process**, and the app acts in the game only on the player's command (`CLAUDE.md` "Ground Rules"). A mute key and a push-to-talk button bound in the game are refused or warned about by today's rules (`ChatMute.Problem`, `PushToTalkButtons.Clash`).
- **DATA-21**: the one input the app may keep besides the picked button is the press that picks it. **DATA-22**: the window sets a key from a masked field and hands it straight to Credential Manager.

## Decision

**The settings window is a set of pages, opened on an overview of the setup's steps and walked in order at the first start; every action runs in the background app, the store of places' update in a child process it starts, and the window only shows, asks and sends.**

**The pages and their order:**

- **Setting Up**, the overview and the first page: each step below with its state, worked out by the background app from what is in place, never from a flag, and for each step not done, what the app is without it.
- **The steps, in the first start's order:**
  1. **Voice Files**: the downloads (ADR 0016), with what is in place.
  2. **Push-to-Talk**: the private and the shared button, each picked or forgotten.
  3. **Voice Chat**: the mute key, F13 to F24, each with what makes it unusable, and Discord's steps with "Send in 5 seconds" and "Test".
  4. **Speaking**: making the clips and the test speech, the playback device, and the Callouts and Debriefs switches.
  5. **Anthropic Key**: the masked field, and whether a key is set.
  6. **Game Data**: the store of places, its build against the game's, and "Update".
  7. **Overlay**: the overlay's hotkey.
- **Phrases**, after the steps: the fixed phrases whose action has no keyboard binding (`docs/voice-commands.md` "The First List"), with the player's bindings while the game runs and the defaults while it does not, as `voice check` gives them. It informs and is not a step.
- **General**, last: Start with Windows, and the game's folder for when Windows refuses the process's path (`docs/game.md`), picked with the UI's folder dialog. Start with Windows stays in the tray too, as Callouts and Debriefs do.
- **The file alone**: debug logging, which is the developer's, and the update feed, until publishing decides the feed (ADR 0045), so that a window never invites a player to point the app at a feed of someone else's.

**The first start:**

- **The background app opens the window by itself** at its start while the settings hold no `setupSeen`, as "Settings…" opens it, once the pipe runs. So it opens after the installer starts the app (`docs/app-install.md` "The Install"), and at each start until the player has seen it, and never again after.
- **`setupSeen` is written** when the window, opened for the first start, closes, whether the player finished the walk or left it. So a player who leaves part-way is not met by the window at every logon.
- **The walk** is the steps in order, each with "Next" and "Skip", from the overview. Leaving part-way is closing the window. Coming back is "Settings…" or the Start menu's shortcut, which open the overview, where each step not done is one click away.
- **What a skipped step leaves the app without**, said on the overview and on its page:
  - Voice Files: no listening and no speaking voice; the app records and reports as without voice.
  - Push-to-Talk: no spoken command or question.
  - Voice Chat: the app can't see whether the chat mutes, so the page says that until the key is bound in the chat, a private command is heard by the chat. It is never marked done, only "check it in your chat".
  - Speaking: missing clips are handled as `docs/voice-speaking.md` "The Clips" says.
  - Anthropic Key: no answers to questions and no debriefs from the LLM; fixed phrases and callouts work.
  - Game Data: stops unnamed, and no answer about a place.
  - Overlay: the overlay only from the tray.

**Each action:**

- **One action runs at a time**, in the background app, and the window disables the others while one runs. The settings' switches stay usable. So no two actions contend for the speaker, the buttons or the mute key.
- **Each action has a kind and an ID** the app gives as it starts it. **Progress** is the latest state alone (a share, or a phase where there is no share), kept by the app and sent at most 4 times a second, so that progress never fills the outbox of 16. **Its end** is an outcome from a fixed set per kind, with no text from the game but what is cleaned (GAME-13). **Cancelling** names the ID.
- **The downloads**: the window asks for the offer, and the app sends each missing file's name, size and host and the total, with an offer ID. The player's "Download" sends that ID, and the app downloads exactly what it offered, or refuses an offer that no longer matches what is missing, so that the consent is always to what was shown. The download, check and unpacking are `setup`'s, moved out of the command into code both the command and the app call. Cancelling deletes what was written, as a failure does.
- **The store of places' update**: the app starts `Mags.exe game-data update --game-folder <folder>` as a child process, directly, never through the shell, with no window and its output read, so that the archive code still runs only in a short-lived process. Its exit code is the outcome, and the build it wrote is read from the file's header, never from its output. The running app reads the new file as it does a replaced one, so no restart is needed. It has no progress and no cancelling: it takes seconds.
- **Sending and testing the mute key** run as `voice mute-key --send` and `--test` do today, with the same refusals, through the same code. Cancelling sends nothing, or lets the key up.
- **Making the clips and the test speech** run on the speaker's thread with the speaking voice it holds, so that no second copy of the voice is loaded, and play on the device the app speaks on. Cancelling the clips stops after the clip being made.
- **When the window closes**, the connection's going cancels the actions that need the player at the window: picking a button, sending and testing the mute key, with the key let up, and the test speech. The downloads, the clips and the store of places' update run to their end, since the player has consented and each leaves its result in place, and the tray's lines show what they left.

**Voice after a download:**

- **This milestone takes #401 in**: the speaker checks its files again, and starts loading the speaking voice when its files have appeared, without freeing a voice already loaded. So ADR 0030's reason holds: nothing is freed and loaded again within a run, and the voice is loaded at most once.
- **When the downloads end**, the app tries voice again, as the tray's "Try voice again" does, and the speaker checks its files. So the first start needs no restart, and the Speaking page can make the clips with the voice just loaded.

**Picking a push-to-talk button:**

- **The background app picks**, with `RawInputButtons.PickAsync`, as `voice pick` does. Since Raw Input is registered once per process, push-to-talk stops reading the buttons for the pick, which ends a press and lets the mute key up, and starts again with the buttons the settings then hold, as a change of buttons does today. So the press that picks never reaches push-to-talk.
- **The picked button's name** ("Right Ctrl", or a controller's button with its product name) is sent to the window and never logged, the one input DATA-21 lets the app keep. The refusals and the warning are `voice pick`'s.

**The overlay's hotkey:**

- **The background app registers it**, with `RegisterHotKey` on the tray's window, since the UI runs only while a window is shown. A press toggles the overlay as the tray's "Overlay" does. `RegisterHotKey` installs no hook and reads no key but its own, and touches nothing of the game (GAME-14, DATA-21).
- **It is picked in the window** by pressing the combination in a field of the UI's own window, which reads only its own key events, and sent to the app as a modifier set and a key. The app checks it against the game's bindings, by the mute key's rule with modifiers, and refuses one bound in the game, naming the action, since a registered hotkey takes the key from every other program and the game's action would stop working. A combination another program registered is refused too. Only a combination the app registered is kept.
- **There is none by default**: the page offers a free combination, so that the app never takes a key from the game unasked.

**The Anthropic key:**

- **`CredentialKeyStore` moves to a project of its own in `src/Shared/`**, which both executables reference, so that one code keeps the key by DATA-15's rule and `scripts/check.ps1`'s layering holds.
- **The masked field** is cleared once the key is kept. The UI writes it, or deletes it, and never reads a key back.
- **`keyChanged`**, with the key's name and nothing else, tells the app, which clears a "key refused" note and works out the step's state again.
- **Whether a key is set** is the app's to say, as `key status` says it, in the overview's state. So the key crosses the pipe in neither direction.

**The console commands' home:**

- **They stay a face of `Mags.exe`**, unchanged, for the developer, the scripts and the tests. They are not on the `PATH`, and no window or document for a player names them.
- **The tray's items that open a terminal for setting up** go: "Set up voice", "Pick push-to-talk buttons" and "Update game data" become items that open the settings window at Voice Files, Push-to-Talk and Game Data. "Report" and "Label entries" keep their terminal until the report window. The tray's notes that name a command (the mute key's) name the page instead.
- **A page is opened** with `--page <name>` when the app starts the UI, and with a `showPage` message when one is connected.

**The protocol:**

- **From the app**: `settings` grows to every setting a page shows, with the picked buttons' names; `setupState`, each step's state; `downloadOffer`; `actionStarted`, `actionProgress` and `actionEnded`; `muteKeys`, F13 to F24 with each one's problem; `playbackDevices`; `phrases`; and `showPage`.
- **From the UI**: one message per setting, as `setCallouts` is (`setDebriefs`, `setStartWithWindows`, `setGameFolder`, `setPlaybackDevice`, `setMuteKey`, `clearButton`, `setOverlayHotkey`); one per action (`offerDownloads`, `startDownloads`, `pickButton`, `sendMuteKey`, `testMuteKey`, `makeClips`, `testSpeech`, `updateGameData`); `cancelAction`; `keyChanged`; and `setupSeen`.
- **Typed messages, never a setting by name and value**, so that each is a case of `PipeMessage` the app handles by an exhaustive switch, and no message can name a setting the window has no page for.
- **The version is raised by one in each task that adds or changes a message.** Both executables come from one package, so no task keeps an older version working.
- **Every list fits the 64 KiB bound**: the phrases, the devices and the mute keys are each well under it.
- **Nothing a message carries is logged**: an action by its kind and outcome alone, and no key, button name, device name or path (`docs/app-pipe.md` "What Is Logged").

## Alternatives

- **The first start decided by what is missing**, opening the window at each start while voice is not set up. Not chosen: a player who wants no voice would meet the window at every logon.
- **The walk as a wizard apart from the settings.** Not chosen: two windows for one set of controls, and a player coming back would meet a walk again instead of the page they want.
- **Picking the button in the UI process.** Not chosen: the UI would need the Raw Input reader moved to `src/Shared/` or copied, and the background app's reader would hear the picking press too, opening the microphone when it was the current button.
- **The store of places' update in the background app.** Not chosen: the archive code would sit in its working set, which ADR 0018 and the command keep out.
- **The clips made in a child process**, as `voice clips` makes them. Not chosen: a second copy of the speaking voice, hundreds of megabytes, beside the one the app holds.
- **A restart after a download, in place of #401.** Not chosen: the first start would end in "quit the app and start it again", which the milestone exists to spare the player, and #401's fix is small.
- **The overlay's hotkey in the UI process.** Not chosen: the UI runs only while a window is shown, so the hotkey could never bring the overlay up.
- **A default hotkey.** Not chosen: any combination may be bound in a player's game, and a registered one takes it from the game.
- **The Anthropic key's state read by the UI.** Not chosen: reading the credential puts the key into the UI process, which only needs to write it.
- **Settings sent by name and value.** Not chosen: the app would have to refuse unknown names at run time, where typed messages refuse them by construction.
- **The update feed and debug logging in the window.** Not chosen for now: neither is a player's setting until publishing decides the feed.

## Consequences

- The window sets a fresh install up without a console command, and the first start needs no restart.
- The background app gains the actions' code: the downloads, the mute key's send and test, the clips and the test speech, moved out of the console commands so that both call one code, and the child process for the store of places. Its working set grows by that code alone, with no model loaded twice.
- A pick stops push-to-talk for up to 10 seconds, so a press during it is not heard.
- The hotkey is the first key the background app registers. The threat model and the requirements for it, for the actions over the pipe and for the key's shared project are #583's.
- A new shared project, holding `CredentialKeyStore`, beside `Mags.Protocol`.
- The tray loses three items that opened a terminal, and `docs/app.md` "The Tray Icon", `docs/app-commands.md`, `docs/voice.md` "Setting Voice Up" and `docs/voice-listening.md` "Picking a Button" describe the window as the player's way and the commands as the developer's.
- The tasks that build it, one session each, in this order:
  1. **The frame**: the pages' navigation, the overview with `setupState` worked out by the app, `setupSeen` and the first start's opening, `--page` and `showPage`, and the General page with its settings.
  2. **The actions over the pipe**: one action at a time, `actionStarted`, `actionProgress` coalesced, `actionEnded`, `cancelAction` and the window's close, with a made-up action in the tests.
  3. **Voice Files**: `setup`'s download moved to code both call, the offer, the consent by its ID, progress and cancelling.
  4. **#401** and voice tried again after the downloads.
  5. **Push-to-Talk**: the pick in the background app around push-to-talk's reader, and forgetting a button.
  6. **Voice Chat**: the mute keys' list, `setMuteKey`, sending and testing.
  7. **Speaking**: the clips and the test speech on the speaker's thread, the playback device, and Callouts and Debriefs.
  8. **Anthropic Key**: the shared project, the masked field and `keyChanged`.
  9. **Game Data**: the child process, its outcome and the build.
  10. **Phrases**: the list the app works out, as `voice check` does.
  11. **Overlay**: `RegisterHotKey`, the check against the bindings, and the page that picks it.
  12. **The tray and the documents**: the three items replaced by pages, the notes that name a command, and the documents that still send a player to a command.
