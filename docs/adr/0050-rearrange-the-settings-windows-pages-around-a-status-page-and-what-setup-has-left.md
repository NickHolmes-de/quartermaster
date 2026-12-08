# Rearrange the Settings Window's Pages Around a Status Page and What Setup Has Left

## Status

Accepted, 2026-12-08. Its "2 minutes after that start" point, under "Game Telemetry, the first step", is superseded by 0051.

## Context

ADR 0047 set the settings window's pages, their order, the first start's walk, and the page the window opens on. The developer used the window as built and asked for six changes (#604 to #610):

- **The window was too small** for the Setting Up overview. #604 made it bigger and scrolls every page, with no decision needed. It is not decided again here.
- **The keys are on three pages**: the push-to-talk buttons on Push-to-Talk, the chat's mute key on Voice Chat and the overlay's hotkey on Overlay. A player looks for "the keys" in one place.
- **Every page shows the link to the background app**, "Connected to the background app", in a pill at its top. The process split is not something a player cares about. What a player does care about has no page: whether the app sees the game, which channel, whether the game's telemetry service answers, and whether the build takes commands as well as giving readings.
- **The window always opens on the overview**, even once every step is done.
- **The microphone can't be picked.** The app listens on Windows' default communications capture device (`docs/voice-listening.md` "The Audio"), while the playback device can be picked on Speaking.
- **There is no About page**: the version, the licence, where to report a problem, and credit to the open-source work the app uses.

Three findings bound the design:

- **Switching telemetry on has no front end.** `TelemetrySetup` checks the channel's `user.cfg` and the user's environment variable and adds what is missing (`docs/telemetry.md` "The Setup Check"), but nothing constructs it. `docs/app.md` "The Tray Icon" describes a "Switch on telemetry" item and a "telemetry is not switched on" problem, and neither is built. So a fresh install can't switch the service on without editing files by hand, and the milestone's aim, a fresh install set up without a console command, is not met. ADR 0003 "Setup" lets the app add what is missing only on the player's click, and GAME-4 allows that one write into the game's folders.
- **What the API offers is known per game run.** `TelemetryActions` reads `ListTriggerableActions` the first time the service answers after the game's start: 4.10 LIVE answers `UNIMPLEMENTED`, and the 5.0 PTU listed 112 actions (`docs/telemetry-signals.md`). The service gives no version of its own.
- **The licences ask for their texts.** MIT and Apache-2.0 require their texts, and Apache-2.0 its NOTICE files, with every copy handed on. The app ships Avalonia (with SkiaSharp and HarfBuzz), Velopack, System.CommandLine, `whisper.cpp`, sherpa-onnx (with ONNX Runtime) and SQLite, and downloads `whisper.cpp`'s model, Kokoro with its voices and misaki's model. `scripts/publish.ps1` ships no documentation files.

This ADR replaces three points of ADR 0047: "The pages and their order", the walk under "The first start", and the window opening on the overview. The rest of ADR 0047 stands, the actions, the protocol's rules and the first start's opening by itself among them.

## Decision

**The settings window gains a Status page, second, that it opens on once no step that counts is left; a Game Telemetry step, first in the walk, that switches the service on at the player's click; one Key Bindings page for every key; an Audio page that picks the microphone too; and an About page, last. The link's pill gives way to a banner shown only while the link is down.**

**The pages, in order:**

1. **Setting Up**, the overview, as ADR 0047 has it.
2. **Status**, which informs and is not a step.
3. **The steps, in the walk's order**: Game Telemetry, Voice Files, Key Bindings, Audio, Anthropic Key, Game Data.
4. **Phrases**, then **General**, as ADR 0047 has them.
5. **About**.

**Status:**

- **The link**: reached, or why not, in the words `LinkState` gives now.
- **The game**: not running, or running on its channel (`appState`'s activity), and the game's build where `Game.log` has named it.
- **Telemetry**: not known while no game folder is known, not switched on, switched on and waiting for the game to load in, or answering (`TelemetryStatus`), with the restart's words while the step shows them, and "Switch on" while a line or the variable is missing, as the step has it.
- **What the build offers**: not known until the service answers in this game run; commands switched off in `user.cfg`, while the check finds the actions' line missing; readings only, when the build takes no actions with that line in place; or readings and commands, with the number of actions. It comes from `TelemetryActions` and the check, never from a build number, so that a patch that adds or drops the actions shows as it is, and a line the player lacks is never mistaken for a build without actions.
- **Voice**: its state as the tray's second line gives it, with "Try voice again" where the tray offers it.
- **The ledger**: recording, or why it can't be written, as the tray's first line gives it.
- **Setup**: how many steps that count are not done ("The opening page"), opening Setting Up.
- **The state crosses the pipe typed**, as ADR 0049 has every message: the telemetry's state and what the build offers in a message of their own, and voice's state as a closed hierarchy of its cases that the UI words. No text from the app's tooltip crosses, and no value from the game but the channel and the build.

**The link's banner:**

- **The pill goes from every page.** While the window can't reach the background app, a banner at the top of every page says why, in `LinkState`'s words, since every page is inert then. While it is reached, the link is one line on Status.

**Game Telemetry, the first step:**

- **Its state** is the setup check's, worked out by the background app in `setupState`: done only while nothing is missing, the actions' line included, even while the service answers. So a player who set the variable alone, which starts the stream on 4.10 LIVE, is offered the rest, and a build that takes actions gets them.
- **"Switch on"** runs `TelemetrySetup.Add` in the background app, as an action of ADR 0047's, on the player's click and never on the app's own (ADR 0003, GAME-4). Its end says what was added, or why it failed, from a fixed set, with no path or value.
- **The restart's words** are `docs/telemetry.md` "Switching It On"'s: quit the RSI Launcher fully, from its tray icon, then start the game again, since a launcher left running starts the game without the new variable. They show while `RestartNeeded` holds, which the game's next start clears. If the service has not answered once the game has run for 2 minutes after that start, Status and the step say the words again, since the launcher may not have been quit.
- **With no game folder known**, the step says so and opens General, where it is set.
- **The tray** shows "Switch on telemetry" while the check finds it off, as `docs/app.md` "The Tray Icon" describes it. The item opens the settings window at Game Telemetry, as ADR 0047's tray items open their pages, and the problem shows as that section says.
- **The skipped step's line**: without telemetry the app records from `Game.log` alone, with no balance and no fuel.

**Key Bindings, one step in place of three:**

- **One page, three sections**: the push-to-talk buttons, private and shared; the chat's mute key, with Discord's steps, "Send in 5 seconds" and "Test"; and the overlay's hotkey. Each section works as its page did.
- **The overview keeps a line for each**, Push-to-Talk, Chat Mute Key and Overlay Hotkey, each with its own state, each opening the page at its section.
- **A section is asked for** with the page, as an optional `section` in `showPage` and `--section` beside `--page`, so that the tray's "Pick push-to-talk buttons" opens the buttons.
- **The walk shows the page once.**

**Audio, in place of Speaking:**

- **Speaking's controls**, and the microphone, picked as the playback device is: "Windows' communications default", or a capture device, opened by its ID at each press.
- **A pick is checked once, as it is made**: the app keeps an ID only when the devices it listed then hold it.
- **A device gone afterwards** is not forgotten: push-to-talk listens on the default until it is back, and voice's line says so, as the playback device is handled (`docs/voice-speaking.md` "Where the App Speaks").
- **No device's name or ID is logged**, as for the playback device.

**The opening page**, when no page is asked for:

- **The UI chooses it**, from the first `setupState` after it connects, since the app works the state out only with a UI connected. Until that comes, and while the link is down, the window shows Status, whose banner says why. A page asked for, by `--page` or `showPage`, is shown as it is and never replaced by the choice.
- **While the setup is not seen**, Setting Up with the walk, as ADR 0047 has it.
- **Otherwise, Setting Up while any step that counts is not done**, else Status.
- **The steps that count** are those without which part of the app does not work: Game Telemetry, Voice Files, the push-to-talk buttons, the clips, the Anthropic key and Game Data. The chat's mute key is never marked done, and the overlay's hotkey only adds a way the tray already gives, so neither counts.
- **A step skipped on purpose still counts**, since a step's state comes from what is in place, never from a flag (ADR 0047). A player who wants no Anthropic key lands on Setting Up, which says what the app is without each step.

**About:**

- **The version** as stamped (`0.4.0+<sha>`), so that a problem reported names its build.
- **"© NickHolmes-de"** and the MIT licence.
- **Links** to the repository and its issues ("Found a problem? File it here"), fixed constants in the UI, opened in the browser, never a URL from a message or a file.
- **A thank-you list** of the open-source work the app uses, each with its licence: Avalonia, with SkiaSharp and HarfBuzz; Velopack; System.CommandLine; `whisper.cpp` and its model; sherpa-onnx, with ONNX Runtime; Kokoro and its voices; misaki's model; and SQLite. The game data's sources are credited by name, UEX and `scunpacked-data`, with no licence claimed for them, since none was found (ADR 0023).
- **"Licences"** shows `THIRD-PARTY-NOTICES.txt` in the page, read from beside the executable: each licence's text, and each Apache-2.0 NOTICE file, taken from each project's release at the version pinned. The file is kept in the repo, and the publish copies it beside the executables, the one documentation file it ships.

**The protocol:**

- **New messages** for Status's telemetry and voice states, for the microphones' list and pick, and for Game Telemetry's action, each typed by ADR 0049's rules.
- **`SettingsPage`** gains `status`, `gameTelemetry`, `keyBindings`, `audio` and `about`, and loses `pushToTalk`, `voiceChat`, `overlay` and `speaking`.
- **The version is raised by one in each task** that adds or changes a message, as ADR 0047 has it.

**The requirements**, each added by the task that builds it:

- **The UI opens only the fixed URLs it is built with**, in `docs/security/local-endpoints.md`.
- **GAME-4's command** is the player's click, on the tray's item or the step's button, sent over the pipe, in `docs/security/requirements-met.md`.
- **LOCAL-13's input checks** name the playback device and the microphone: each picked only when the devices the app listed hold its ID. `docs/app-pipe.md` cites LOCAL-13 for the playback device, which the requirement does not yet name.

## Alternatives

- **Keep the link's pill, smaller.** Not chosen: it says the same on every page and is about the process split, which the player doesn't need while it works.
- **Status first, before Setting Up.** Not chosen: the first start walks from the overview, and a player coming back to finish setting up finds it where it was.
- **A step's skip stored, so that a skipped step does not count.** Not chosen: ADR 0047 works each step's state out from what is in place, and a stored skip would be one more flag for a window that already says what each step leaves out.
- **The app choosing the opening page**, passed as `--page`. Not chosen: it works the setup's state out only with a UI connected, so it would have to read the disk at every start of the UI for one choice the UI can make from the state it is sent anyway.
- **Every step counting for the opening page.** Not chosen: the mute key is never done, so the window would never open on Status.
- **The API's version shown as a number.** Not chosen: the service gives none, and a build number says nothing of whether it takes actions.
- **Telemetry switched on only from the tray.** Not chosen: the walk would leave out the one step without which the ledger has no balance or fuel.
- **The notices opened in the default text editor.** Not chosen: it hands a file to whatever program is associated, where the page can show it as text itself.
- **Phrases folded into Key Bindings.** Not chosen: it lists the game's bindings, not the app's keys, and is not a step.
- **A link to the developer's Patreon page.** Not chosen: the developer decided against it.

## Consequences

- A fresh install switches telemetry on from the window, and the milestone's aim holds.
- The window opens where there is something to do, and on Status otherwise.
- The tray's "Switch on telemetry" and its problem, which `docs/app.md` describes, are built, and the document stops describing what isn't there.
- `TelemetrySetup` is constructed by the background app, and its check runs while a window or the tray shows its state.
- Push-to-talk opens the microphone by its ID, and `docs/voice-listening.md` "The Audio" changes with it.
- The publish ships one text file beside the executables.
- `docs/app.md` "The UI Executable" and "The Tray Icon", `docs/app-pipe.md`, `docs/voice-listening.md`, `docs/voice-speaking.md` and `docs/telemetry.md` "The Setup Check" follow, each in the task that changes it.
- ADR 0047's status names the points this ADR replaces once it is accepted.
- The tasks that build it, one session each, in this order:
  1. **#606**: Status, the banner and the opening page, with the voice and telemetry states it shows.
  2. **#607**: Game Telemetry, its action, the step's state and the tray's item and problem.
  3. **#608**: Key Bindings, its sections and `section` in `showPage`.
  4. **#609**: Audio and the microphone.
  5. **#610**: About and `THIRD-PARTY-NOTICES.txt`.
