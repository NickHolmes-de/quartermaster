# Voice

How the player speaks to the app and how a spoken command is carried out in the game (`docs/brief.md` "Voice"). It covers switching voice on and off, push-to-talk and its two modes, the audio, the fixed phrases and how they are matched, carrying out a command, confirming a destructive one, what the player hears back, and what voice adds to the tray and the log. Every example here is made up.

Decided elsewhere:

- **Speech-to-text** is `whisper.cpp` on the CPU, in the background app's process (ADR 0013).
- **Text-to-speech** is Kokoro through sherpa-onnx (ADR 0015).
- **The LLM's tools, its allow-list and its limits** are #135's design. A clip that matches no fixed phrase is handed to it ("Matching").
- **The callouts, the debriefs and when the app speaks** are #136's design. This document names only the clips a command needs ("What the Player Hears").

The work is #137 (the button and the audio), #138 (the fixed phrases) and #139 (carrying out a command).

## Switching Voice On and Off

- **The tray menu's "Voice" item**, with a check mark, switches it on and off. The choice is kept in the settings, so that voice is on again after a restart if it was on. It is off until the player first switches it on, since the model is placed by hand (ADR 0013).
- **Switching on** checks the pinned DLLs and the model (DEV-13), loads the model, and starts reading the push-to-talk buttons. It needs at least one button picked ("Picking a Button"). A check that fails leaves voice off, with the reason in the tray ("The App's States").
- **Switching off** stops reading the buttons, frees the model and the capture's buffer, and ends voice's thread. Nothing of voice is loaded or runs while it is off, so that the app keeps its targets without voice (`docs/brief.md` "Runs on Its Own").
- **Voice runs whether or not the game does.** A command needs the game, but a question about the ledger (#142) does not, and the model loads in about 0.15 s, so there is little to gain by unloading it with the game.
- **The settings are read again at each switch-on**, so that a button picked with the console command takes effect at the next switch-on.

## Push-to-Talk

The app listens only while the player holds a push-to-talk button (DATA-14, GAME-11). The button is one the player picks: a key, or a button on a HOTAS or other game controller. A Stream Deck key comes in Phase 4.

### The Two Modes

Each mode has a button of its own, so that the player chooses at each press who hears them. Both are for a player with a voice chat, such as Discord, on an open microphone. Either button may be left unpicked.

- **Private**: the chat must not hear the command. The microphone is shared, so the app mutes the chat while the button is held, by holding down the chat's own push-to-mute key ("Muting the Chat"). The answer plays only to the player.
- **Shared**: the chat is left open, so that it hears the command, as when a crew should know the gear is coming down. The answer plays only to the player: letting the chat hear it too is parked (#151).
- **A player whose chat is on push-to-talk** needs only the private mode, and holds the chat's own key as well when the chat should hear.
- **One press at a time**: while one button is held, the other is ignored until the first is released. The same button can't be both.

### Muting the Chat

The app holds down a key the chat binds to push-to-mute, sent with `SendInput` as a scan code, so that nothing touches the chat's process, as nothing touches the game's.

- **The key is F13 by default**, and the player may pick another of F13 to F24. The key is sent to whatever window has the focus, which during play is the game, so it must be one the game does nothing with. No keyboard has these keys, so no default binding uses them. But the game knows them, and a player may have bound them, as Stream Deck and HOTAS software often map their buttons to F13 to F24 for that very reason.
- **So the key is checked against the player's bindings** (`BindingStore.Current`, `docs/bindings.md` "The Merge") at each private press. A key bound to any action is not sent, and the press is refused as a mute that fails is (below), since holding it would act in the game. `quartermaster voice mute-key` names the action it is bound to, and offers the next free key of F13 to F24.
- **The mute key goes down at the button's press, before the microphone opens, and up after it closes**, so that the chat never hears the start or the end of the command.
- **Its up is always sent**: at the button's release, at the 15-second limit, when voice is switched off, and at shutdown, so that the chat is never left muted.
- **Setting it up in Discord**: Discord's settings, "Keybinds", "Add a Keybind", the action "Push to Mute", then "Record Keybind". F13 can't be pressed by hand, so `quartermaster voice mute-key --send` sends it once, five seconds after it starts, while Discord records. `quartermaster voice mute-key --test` holds it for five seconds, so that the player sees Discord's mute icon come on. Other chats with a push-to-mute key are set up the same way.
- **A mute that fails**: the app can't see whether the chat muted, since it never reads the chat's process. What it can see is the key bound in the game (above), and `SendInput` refusing the key, as it does when the chat runs as administrator and the app does not. Then the private press opens no microphone, the player hears the refusal clip ("What the Player Hears"), and the tray shows the problem. So a private command is never captured while the chat may hear it. A key the chat simply ignores is what `--test` is for.

### Reading the Button

The buttons are read with Raw Input (`RegisterRawInputDevices`), called through `LibraryImport`, so that the app needs no package and stays AOT-clean. Raw Input reads a device without opening it for exclusive use and without a hook, so it neither changes what the game sees nor touches its process (DATA-21).

- **Voice's own thread** has a message-only window that receives `WM_INPUT`, registered with `RIDEV_INPUTSINK`, so that the input arrives while the game has the focus. It is not the tray's UI thread, so that a press is never queued behind a menu, and the thread exists only while voice is on.
- **A key**: the keyboard is registered (usage page 1, usage 6). Each `RAWKEYBOARD` gives the key's scan code and its `E0` flag, which is how the button is kept, as the bindings send keys ("Sending" in `docs/bindings.md`). A key that is not the picked one is dropped at once: nothing of it is kept, logged or passed on (DATA-21).
- **A controller button**: joysticks and gamepads are registered (usage page 1, usages 4 and 5). Each `WM_INPUT` holds the device's HID report, and the HID parser in `hid.dll` (`HidP_GetUsages`, with the preparsed data from `GetRawInputDeviceInfo`) gives the buttons held. Only the picked button's state is kept; the rest of the report, axes included, is dropped.
- **A device is known by its vendor and product ID**, read from `GetRawInputDeviceInfo`, and by the button's usage. Two devices of the same model are told apart by the device's interface path, which is kept too. If the path is no longer there, as after a move to another USB port, the first device of that model is used.
- **A device that goes away and comes back** (`WM_INPUT_DEVICE_CHANGE`) is found again. While it is gone, its button can't be held, and the tray shows that the button's device is missing.
- **No low-level hook** (`WH_KEYBOARD_LL`, `WH_MOUSE_LL`) is ever installed (DATA-21), since that is what keyloggers use and what security tools flag.
- **A mouse button can't be picked**, since a press of it would also go to the game.

### Picking a Button

`quartermaster voice pick private` and `quartermaster voice pick shared`, console commands, pick each button. The tray menu opens them in a terminal, as it opens the report (`docs/app.md` "The Console Commands").

- **It waits up to 10 seconds for one press**, on any keyboard or game controller, with the same Raw Input reading as above. The first key or button that goes down is the one picked. That press is the one input the app may keep besides the picked button (DATA-21).
- **It names what it heard** for the player to check, such as "Right Ctrl" or "button 5 on a controller 1234:ABCD", with the device's product name where Windows gives one (`HidD_GetProductString`, on a handle opened with no access rights). The name is shown only in the console, never logged.
- **It refuses** a mouse button and the other mode's button. **It warns** when the key is bound in the game after the merge (`docs/bindings.md` "The Merge"), naming the action, since the game sees the press too. A controller button's use in the game can't be checked, since the app reads only keyboard bindings.
- **The choice is kept in the settings** (`docs/app.md` "The Settings"): per mode, the kind (key or controller), and for a key its scan code and `E0` flag, for a controller its vendor and product ID, the device's interface path and the button's usage. The mute key and whether voice is on are kept there too.
- **Both the command and the background app write the settings**, so each write reads the file again and changes only the setting it is for, through the temporary file `docs/app.md` describes, so that neither overwrites the other's change.
- **`quartermaster voice clear private`** forgets a button.

## The Audio

- **The microphone opens at the button's press and closes at its release, or after 15 seconds**, whichever comes first (DATA-14). Nothing is captured at any other time.
- **WASAPI in shared mode**, on Windows' default communications capture device (`eCommunications`), which is the headset a player chats on, with `AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM` and `AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY`, so that Windows delivers 16 kHz mono 16-bit samples and the app needs no resampler (ADR 0013). The COM calls are made through source-generated COM interop, which is AOT-clean.
- **The client is created and started at the press**, and released at the release, so that the microphone is not held open between presses. #137 measures the time from the press to the first sample; if the start of a command is lost, a `bug` is filed.
- **The samples go into one buffer of 15 seconds** (240,000 samples), allocated at switch-on, converted to the 32-bit floats `whisper_full` takes, and handed to it in memory (DATA-18). Nothing is written to a file, a temporary one included.
- **The buffer is cleared** once the text is recognised, so that the voice is held no longer than its exchange (DATA-18). The text is held only until its commands are carried out or handed on (DATA-19).
- **A clip under 0.3 seconds is dropped**, as a button touched by mistake, and nothing is said.
- **A clip cut at 15 seconds is dropped**, since a command takes a few seconds and a stuck button gives only noise, and the player hears the "too long" clip.
- **A microphone Windows' privacy settings deny** (`E_ACCESSDENIED` from `IAudioClient::Initialize`) is named in the tray: microphone access is off for the app in Windows' settings. Any other failure to open it is shown as the microphone being unavailable.
- **Recognition runs on a worker thread** at the release, off voice's thread and off the dispatcher, so that the next press and the recorder are never held up.

## The Fixed Phrases

Common and urgent commands, recognised on the PC, so that they are instant and work offline (`docs/brief.md` "Voice"). Each must pass the test for a feature: it saves the player a step the game makes hard. Each of these is an action on the keyboard that the player needs at a moment when both hands fly, on the approach, in a fight or in an emergency, so that reaching for the key costs control of the ship. An action already on the stick by default, such as boost or quantum travel, fails the test.

### The First List

Each phrase maps to exactly one action of the bindings table, known by its action map and name (GAME-15, `docs/bindings.md` "The Table"). The variants are the other ways of saying it that match.

| Phrase | Variants | Action | Default key |
|---|---|---|---|
| deploy landing gear | gear down, landing gear down | `spaceship_movement` / `v_deploy_landing_system` | none |
| retract landing gear | gear up, landing gear up | `spaceship_movement` / `v_retract_landing_system` | none |
| toggle landing gear | landing gear | `spaceship_movement` / `v_toggle_landing_system` | `n` |
| enable vtol | vtol on | `spaceship_movement` / `v_vtol_on` | none |
| disable vtol | vtol off | `spaceship_movement` / `v_vtol_off` | none |
| toggle vtol | vtol | `spaceship_movement` / `v_vtol_toggle` | `k` |
| request landing | request landing permission | `spaceship_movement` / `v_atc_request` | `lalt+n` |
| open the doors | open doors, open all doors | `spaceship_general` / `v_open_all_doors` | none |
| close the doors | close doors, close all doors | `spaceship_general` / `v_close_all_doors` | none |
| lock the doors | lock doors, lock all doors | `spaceship_general` / `v_lock_all_doors` | none |
| unlock the doors | unlock doors, unlock all doors | `spaceship_general` / `v_unlock_all_doors` | none |
| lights on | headlights on | `lights_controller` / `v_lights_on` | none |
| lights off | headlights off | `lights_controller` / `v_lights_off` | none |
| toggle lights | lights, headlights | `lights_controller` / `v_lights` | `l` |
| launch decoys | decoys, flares | `spaceship_defensive` / `v_weapon_countermeasure_decoy_launch` | `h` |
| panic decoys | dump decoys | `spaceship_defensive` / `v_weapon_countermeasure_decoy_launch_panic` | none |
| deploy noise | noise, chaff | `spaceship_defensive` / `v_weapon_countermeasure_noise_launch` | `j` |
| eject | punch out | `seat_general` / `v_eject` | `ralt+y` |
| self destruct | initiate self destruct | `spaceship_general` / `v_self_destruct` | `backspace` |

- **The phrases for one state and their toggles are each their own action**, with no fallback from one to the other, so that a phrase never does the opposite of what it says (waiting on #152). On 4.10 the phrases for one state need the player to bind their action once in the game: `quartermaster voice check` lists every phrase whose action has no keyboard binding after the merge (`docs/bindings.md` "The Merge"), and the telemetry service takes none of them on 4.10.
- **The list is in the code**, as one table of phrase, variants and action, so that a test checks every action is in the bindings table, and every phrase and variant is unique once normalised ("Matching").
- **A phrase is added** only with its reason against the test above, in this document's table.
- **The press is `Press.For` the action's activation mode** (`docs/bindings.md` "Press Types"): `v_self_destruct`'s `delayed_press_medium` gives a hold past its 0.5 s threshold, and the rest a tap or a press.
- **Cancelling a self-destruct is not a phrase**, since its action is the same one, and sent with no countdown running it would start one.

### Matching

The fixed phrases are matched in the app's code on the model's text (ADR 0013):

- **The prompt** given to `whisper.cpp` holds every phrase's words and the game's ship and place names a player is likely to say, so that the model spells them as the table does ("vtol", not "veto"). It is built from the phrase table, so that a new phrase is in it.
- **The text is normalised**: lower-cased, its punctuation other than commas taken out, hyphens made spaces ("self-destruct" is "self destruct"), and runs of spaces made one.
- **It is split into parts** at each comma, " and ", " then " and " and then ", so that one utterance may hold several commands (GAME-15).
- **Each part drops "please" at either end and a leading "now"**, and must then equal a phrase or a variant word for word. There is no fuzzy matching, so that a near miss is never the wrong action.
- **All or nothing**: when every part matches, the parts are the utterance's commands, in the order spoken. When any part matches nothing, the whole text is handed to the LLM (#142, #143), since a part that is not a command may make the utterance a question ("what does deploy landing gear cost"). Until those are built, and whenever the LLM is not available, the player hears the "not understood" clip.
- **At most three commands** are carried out from one utterance (GAME-17). Of more, the first three are carried out and the player hears the "too many" clip for the rest.
- **The confirmation phrases** ("Destructive Actions") are matched the same way, but only as a whole utterance of their own.
- **A clip with no speech**, whose text is empty or only the model's noise markers (such as `[BLANK_AUDIO]`), is dropped, and nothing is said.

## Carrying Out a Command

Each command is queued on the input queue (`InputQueue`, `docs/bindings.md` "Sending") on the dispatcher, in the order spoken, as one press of its action's binding and nothing more (GAME-15). The app adds no waits between the commands of an utterance; the queue sends them one after the other.

- **Through the telemetry service where it takes the action**, otherwise as scan codes from the player's bindings, as the queue does for every action. On 4.10 every action goes as scan codes.
- **The focus** (GAME-12): for scan codes, the queue checks before each step that puts a key down that the game's window is the foreground window, and lets every key go even when the focus moves part-way (`docs/bindings.md` "Focus"). A command whose check fails is not sent, and is not sent later either: the player hears the "no focus" clip, and says it again once the game has the focus. A command held back until the focus returns would act at a moment the player did not choose.
- **Not sent for another reason**: the action has no keyboard binding (the "not bound" clip), its key can't be sent, or Windows refuses the input, as it does when the game runs as administrator and the app does not (the "refused" clip).
- **When one command of an utterance is not sent**, the commands after it are still sent, since each is its own (GAME-15), and the player hears the first reason.
- **Only on the player's command** (`CLAUDE.md` "Ground Rules"): nothing is sent but the commands of an utterance spoken while push-to-talk was held, and nothing is repeated without a new utterance (GAME-11, GAME-15).
- **A command reaches the game only while it runs**: with no game, the player hears the "no game" clip.

## Destructive Actions

An action is destructive when it can't be undone and costs the player their ship, their seat or their life: eject (`v_eject`), self-destruct (`v_self_destruct`), and, if they are ever phrases, emergency exit (`v_emergency_exit`) and force respawn (`force_respawn`). The phrase table marks each, and a test checks that these four are marked wherever they appear.

- **A destructive command is not sent at once.** The player hears its question clip ("Eject? Say confirm."), and the app waits for the confirmation (GAME-11).
- **The confirmation is "confirm"**, or "confirmed", spoken alone as a new push-to-talk utterance, recognised on the PC as a fixed phrase. It is never the LLM's judgement, and never part of the utterance that held the command, so that it is a second, deliberate act.
- **The time-out is 10 seconds** from the end of the question clip, time to press and say one word, and short enough that a confirmation can't be given for a moment that has passed. Once it passes, the command is dropped, and the player hears the "cancelled" clip.
- **"Cancel"**, or any other utterance, drops the waiting command, and the player hears "cancelled". Any other utterance is then handled as itself, so that a "launch decoys" in that moment is not lost.
- **With nothing waiting**, "confirm" is no command, and the player hears "Say again.", so that a confirmation never carries over to a later command.
- **One waits at a time**: a second destructive command replaces the first, with its own question and time-out.
- **In an utterance of several commands**, the others are carried out, and the destructive one waits for its confirmation.
- **The confirmed command goes through "Carrying Out a Command"** as any other, the focus check included, so that a confirmation given with the game in the background sends nothing.
- **The LLM's choice of a destructive action** is confirmed the same way (#143).

## What the Player Hears

Quiet by default (`docs/brief.md` "Voice"): a command that was sent gets a short tone, since the game shows the result, and a command that was not sent gets a spoken clip saying why. The clips are prerecorded in the Kokoro voice (ADR 0015), so that they play at once. The wording below is the recommendation; #136 may refine it with the other callouts.

| When | What plays |
|---|---|
| Every command of an utterance sent | a short acknowledgement tone |
| Not understood, or the LLM not available | "Say again." |
| A part not sent: no focus | "The game needs the focus." |
| A part not sent: no keyboard binding | "That command has no key." |
| A part not sent: refused by Windows or the game | "The game refused that." |
| No game running | "The game isn't running." |
| More than three commands | "Only the first three." |
| A clip cut at 15 seconds | "Too long." |
| The mute key refused in private mode | "Can't mute the chat." |
| A destructive command waiting | its question, such as "Eject? Say confirm." |
| A confirmation not given, or cancelled | "Cancelled." |

- **They play only to the player**, on Windows' default playback device, never to the chat (#151).
- **Until the clips exist** (#141, #144), #139 plays a Windows system sound for a refusal and none for success, and the log records which clip it stands in for.

## The App's States

Voice is independent of recording, so it is shown beside the app's state (`docs/app.md` "Its States"), not as a case of it.

- **`VoiceStatus`**, a union of `Off`, `On` and `Problem`, with the problem's reason as a case of its own, so that a new reason is a compile error until it has a text, as `AppStatus` is. `BackgroundApp` works it out at each change.
- **The reasons**: the model or a DLL missing or failing its check, no button picked, a picked button's device missing, the microphone denied or unavailable, and the mute key refused or bound in the game.
- **The tooltip and the menu's status line** add a second line: "Voice on", "Voice off", or the problem, named, such as "Voice: microphone access is off in Windows' settings".
- **A problem** shows once as a notification, as the app's problems do, with no value in it. A problem that comes from the player's own choice, voice off, shows none.
- **The menu** gains "Voice", with its check mark, and "Pick push-to-talk buttons", which opens `quartermaster voice pick private` in a terminal; the command then offers the shared one.

## The App's Log

What happened, never what was said or answered (DATA-5, DATA-19):

- **Voice** switched on or off, the model loaded and the time it took, a check failed and which file by its pinned name.
- **A press**: its mode, and whether the mute key was sent. Never which key or button, or a device's name or IDs (DATA-21).
- **A clip**: its length in milliseconds, dropped as too short or too long, or the microphone failing by its error code.
- **Recognition**: the time from the release to the text, and from the release to the commands, so that #146 can measure them; the count of parts; each command matched, by the phrase table's name for it (`deploy_landing_gear`); or that the text matched nothing and was handed on.
- **Carrying out**: each command sent, or not sent and why; a confirmation asked, given, cancelled or timed out; the limit of three reached.
- **Never** the text, a part of it, a token, the prompt, or the audio. The test of DATA-20 feeds made-up utterances with marker words through matching and carrying out, and fails if a marker reaches the log.

## Where the Code Lives

- **`Quartermaster.Voice`**, a new project in `src/Quartermaster.Voice/` that references only `Quartermaster.Core`, holds push-to-talk, the capture, the speech-to-text's interop, the phrase table and the matching, so that voice's native interop stays out of the ledger and the game's sources (ADR 0011). #137 adds it to `docs/app.md` "The Projects".
- **The executable joins it** to the input queue and the tray, in `App`, as it joins the other layers: a matched command goes to the dispatcher, which queues its press.
- **The tests** stand the devices, the microphone, the speech-to-text and the input queue behind interfaces, so that no test needs a device, a model or the game.
