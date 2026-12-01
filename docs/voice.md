# Voice

How the player speaks to the app, how a spoken command is carried out in the game, and what the app says (`docs/brief.md` "Voice"). It covers switching voice on and off, push-to-talk and its two modes, the audio, the fixed phrases and how they are matched, carrying out a command, confirming a destructive one, the LLM (its tools, what it may be sent, its limits, the keys and what works without it), what the player hears back, when the app speaks unasked, the callouts, the clips, the debriefs, and what voice adds to the tray and the log. Every example here is made up.

Decided elsewhere:

- **Speech-to-text** is `whisper.cpp` on the CPU, in the background app's process (ADR 0013).
- **Text-to-speech** is Kokoro through sherpa-onnx (ADR 0015).
- **The LLM is called** through Anthropic's Messages API with `HttpClient` and source-generated JSON (ADR 0012).
The work is #137 (the button and the audio), #153 (setting the mute key up), #138 (the fixed phrases), #139 (carrying out a command), #140 (the keys), #141 (speaking dynamic text), #142 (questions about the ledger), #158 (questions about fuel, and measuring the questions), #143 (commands the LLM chooses), #144 (the callouts and the clips), #159 (the fuel for the trip), #145 (the debriefs) and #175 (questions about places, from the store of `docs/locations.md`).

## Switching Voice On and Off

- **The tray menu's "Voice" item**, with a check mark, switches it on and off. The choice is kept in the settings, so that voice is on again after a restart if it was on. It is off until the player first switches it on, since the model is placed by hand (ADR 0013).
- **Switching on** needs at least one button picked ("Picking a Button"), checks the pinned DLLs and the model and loads the model ("The Speech Model"), allocates the clip's buffer, and starts reading the push-to-talk buttons. It starts loading the speaking voice on a worker thread ("The Speaking Voice"). A check that fails leaves voice off, with the reason in the tray ("The App's States"), and the setting as it was, so that a switch-on that failed is not tried again at the next start.
- **Switching off** first ends the LLM's exchange in flight and drops a destructive command waiting for its confirmation, so that neither sends anything once voice is off ("One Exchange"). It then ends a press, letting the mute key up, stops reading the buttons, and frees the model, at once or, while a clip is being recognised, once that clip is done (that clip is not carried out), without waiting for it, and the capture's buffer. The speaker's thread is ended and the speaking voice freed off the dispatcher, so that the switch-off never waits for them (`docs/app.md` "Shutting Down"). Nothing of voice is loaded or runs while it is off. The speaking voice's libraries keep about 50 MB once it is freed, which a restart of the app gives back (ADR 0017, `docs/brief.md` "Runs on Its Own").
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

- **The key is F13 by default**, the setting `muteKey` by the game's name for it, and the player may pick another of F13 to F24 with `quartermaster voice mute-key` (`MuteKeyCommand`). The key is sent to whatever window has the focus, which during play is the game, so it must be one the game does nothing with. No keyboard has these keys, so no default binding uses them. But the game knows them, and a player may have bound them, as Stream Deck and HOTAS software often map their buttons to F13 to F24 for that very reason.
- **So the key is checked against the player's bindings** (`BindingStore.Current`, `docs/bindings.md` "The Merge") at each private press, by its scan code (`GameKeys.BoundTo`), so that a key with two names is found by either. The player's file is read while the game runs, and the defaults while it does not. A key bound to any action, with or without modifiers, is not sent, and the press is refused as a mute that fails is (below), since holding it would act in the game. The check is `ChatMute.Problem`, the one rule a press and `quartermaster voice mute-key` both apply. A mute key must also be no picked push-to-talk button (`PushToTalkButtons.Holding`), the pick's rule the other way round, so that a button can't end up as a mute key the player accepts later. `quartermaster voice mute-key` names the action the key is bound to, or the button it is, and offers the next key of F13 to F24 that is neither, going round from the one after it; the key taken is kept in the settings (`SettingsStore.Update`) and used from voice's next switch-on. `--send` and `--test` refuse a key bound in the game, since it would act there, and one that is a push-to-talk button.
- **The mute key goes down at the button's press, before the microphone opens, and up after it closes**, so that the chat never hears the start or the end of the command.
- **Its up is always sent**: at the button's release, at the 15-second limit, when voice is switched off, and at shutdown, so that the chat is never left muted.
- **Setting it up in Discord**: Discord's settings, "Keybinds", "Add a Keybind", the action "Push to Mute", then "Record Keybind". F13 can't be pressed by hand, so `quartermaster voice mute-key --send` sends it once, five seconds after it starts, while Discord records. `quartermaster voice mute-key --test` holds it for five seconds, so that the player sees Discord's mute icon come on. Ctrl+C during either stops it without ending the process at once: `--send` sends nothing, and `--test` lets the key up before it exits, since F13 to F24 can't be let up by hand and the chat would stay muted. The game's action a bound key is named after is cleaned before it is printed (ADR 0008). Other chats with a push-to-mute key are set up the same way.
- **A mute that fails**: the app can't see whether the chat muted, since it never reads the chat's process. What it can see is the key bound in the game (above), and `SendInput` refusing the key, as it does when the chat runs as administrator and the app does not. Then the private press opens no microphone, the player hears the refusal clip ("What the Player Hears"), and the tray shows the problem with the command to run, `quartermaster voice mute-key`. So a private command is never captured while the chat may hear it. A key the chat simply ignores is what `--test` is for.

### Reading the Button

The buttons are read with Raw Input (`RegisterRawInputDevices`), called through `LibraryImport`, so that the app needs no package and stays AOT-clean. Raw Input reads a device without opening it for exclusive use and without a hook, so it neither changes what the game sees nor touches its process (DATA-21).

- **Voice's own thread** has a message-only window that receives `WM_INPUT`, registered with `RIDEV_INPUTSINK`, so that the input arrives while the game has the focus. It is not the tray's UI thread, so that a press is never queued behind a menu, and the thread exists only while voice is on. A start whose window can't be created or registered undoes itself: the thread has ended and the controllers' data, with its unmanaged memory, is freed, and push-to-talk stops the reader too, so that a failed switch-on leaves nothing behind. A stop waits up to 1 s for the thread, and one that has not ended by then keeps the controllers' data until the process ends, so that nothing reads freed memory.
- **Only what a picked button needs is registered**: the keyboard when a key is picked, the controllers when a controller's button is. The picking registers both.
- **A key**: the keyboard is registered (usage page 1, usage 6). Each `RAWKEYBOARD` gives the key's scan code and its `E0` flag, which is how the button is kept, as the bindings send keys ("Sending" in `docs/bindings.md`). A key that is not the picked one is dropped at once: nothing of it is kept, logged or passed on (DATA-21), and the bytes Raw Input gave are cleared once read. A key down the keyboard repeats while it is held is not a new press. A key that software sends with `SendInput`, as Stream Deck and HOTAS software do, is read like any other, so that such a key can be the button.
- **A controller button**: joysticks and gamepads are registered (usage page 1, usages 4 and 5). Each `WM_INPUT` holds the device's HID report, and the HID parser in `hid.dll` (`HidP_GetUsages`, with the preparsed data from `GetRawInputDeviceInfo`) gives the buttons held. Only the picked button's state is kept; the rest of the report, axes included, is dropped. A report of a device that holds no picked button is not parsed at all. When Raw Input batches several reports, the last is the state.
- **A report costs no allocation**, since a joystick reports whenever an axis moves, hundreds of times a second: each input's header is read alone first (`RID_HEADER`, into the stack), so that the report of a device not watched is never copied; a watched one is copied into one buffer kept for the reader, and parsed in place into a buffer of usages kept per controller (`RawInputData.HeldButtons`, with `HidP_GetUsages` taking spans). Both buffers are cleared once the input is handled, so that nothing of a key or of a button not picked stays in memory (DATA-21). A test checks that the parse allocates nothing.
- **A device is known by its vendor and product ID**, read from `GetRawInputDeviceInfo`, and by the button's usage. Two devices of the same model are told apart by the device's interface path, which is kept too. If the path is no longer there, as after a move to another USB port, the first device of that model is used.
- **A device that goes away and comes back** (`WM_INPUT_DEVICE_CHANGE`) is found again. While it is gone, its button can't be held, and the tray shows that the button's device is missing.
- **No low-level hook** (`WH_KEYBOARD_LL`, `WH_MOUSE_LL`) is ever installed (DATA-21), since that is what keyloggers use and what security tools flag.
- **A mouse button can't be picked**, since a press of it would also go to the game.

### Picking a Button

`quartermaster voice pick private` and `quartermaster voice pick shared`, console commands, pick each button. The tray menu opens them in a terminal, as it opens the report (`docs/app.md` "The Console Commands").

- **It waits up to 10 seconds for one press**, on any keyboard or game controller, with the same Raw Input reading as above. The first key or button that goes down is the one picked. That press is the one input the app may keep besides the picked button (DATA-21).
- **It names what it heard** for the player to check, such as "Right Ctrl" or "button 5 on a controller 1234:ABCD", with the device's product name where Windows gives one (`HidD_GetProductString`, on a handle opened with no access rights). The name is shown only in the console, never logged.
- **It refuses** a mouse button, the other mode's button and the chat's mute key, by the rule `PushToTalkButtons.Clash` holds, which `voice mute-key` applies the other way round ("Muting the Chat"). **It warns** when the key is bound in the game after the merge (`docs/bindings.md` "The Merge"), naming the action, since the game sees the press too. A controller button's use in the game can't be checked, since the app reads only keyboard bindings.
- **The choice is kept in the settings** (`docs/app.md` "The Settings"): per mode, the kind (key or controller), and for a key its scan code and `E0` flag, for a controller its vendor and product ID, the device's interface path and the button's usage. In the code a button is the union `PushToTalkButton(KeyButton, ControllerButton)`, each case with only its own fields, so that the rules over it (the same button, the mute key, the matching) are exhaustive switches; the file keeps it flat, every field with 0 or null for the other kind's, mapped once as it is read and written. The mute key, whether voice is on, and whether the callouts and the debriefs are on ("Silencing") are kept there too.
- **Both the command and the background app write the settings**, so each write reads the file again and changes only the setting it is for, through the temporary file `docs/app.md` describes, so that neither overwrites the other's change.
- **After the private button**, `pick private` asks whether to pick a shared one too (`y`, or Enter for no), so that the tray's one item sets both.
- **`quartermaster voice clear private`** forgets a button.
- **A change takes effect at the next switch-on**, which reads the settings again.

## The Audio

- **The microphone opens at the button's press and closes at its release, or after 15 seconds**, whichever comes first (DATA-14). Nothing is captured at any other time.
- **WASAPI in shared mode**, on Windows' default communications capture device (`eCommunications`), which is the headset a player chats on, with `AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM` and `AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY`, so that Windows delivers 16 kHz mono 16-bit samples and the app needs no resampler (ADR 0013). The COM calls are made through source-generated COM interop, which is AOT-clean.
- **The client is created and started at the press**, on a thread of its own in the multithreaded apartment, and stopped and released at the release, so that the microphone is not held open between presses. The thread polls the client every 10 ms. Each clip's line in the log gives the time from the press to the first sample: in the first test it was 74 ms, well under the time a player takes to start speaking, so the start of a command is not lost. If it is, a `bug` is filed.
- **Each packet is handed on as a span over the client's own memory**, before the client is given it back (`WasapiMicrophone`), so that nothing of what was said is copied on the way; a packet the client marks silent is handed on as zeros.
- **The samples go into one buffer of 15 seconds** (240,000 samples), allocated at switch-on, converted to the 32-bit floats `whisper_full` takes, and handed to it in memory (DATA-18). Nothing is written to a file, a temporary one included.
- **The buffer is cleared** once the text is recognised, so that the voice is held no longer than its exchange (DATA-18).
- **A press while the last clip is still being recognised is ignored**, since the one buffer still holds that clip. The text is held only until its commands are carried out or handed on (DATA-19).
- **A clip under 0.3 seconds is dropped**, as a button touched by mistake, and nothing is said.
- **A clip cut at 15 seconds is dropped**, since a command takes a few seconds and a stuck button gives only noise, and the player hears the "too long" clip.
- **A microphone Windows' privacy settings deny** (`E_ACCESSDENIED` from `IAudioClient::Initialize`) is named in the tray: microphone access is off for the app in Windows' settings. Any other failure to open it is shown as the microphone being unavailable.
- **Recognition runs on a worker thread** at the release, off voice's thread and off the dispatcher, so that the next press and the recorder are never held up.
- **Push-to-talk's lock** covers a press's state, the buffer, and the press's start: the mute key's down and the microphone's open, which WASAPI may take up to 5 s for, as a Bluetooth headset waking does. It is held on voice's thread, so a release, the limit's cut or the samples wait for an open in progress. Voice's state (`PushToTalk.Status`) is published as one reference after each change and read without the lock, so that the frames' callouts, the debriefs, the fuel for the trip and the tray's menu never wait on an open. The capture is closed outside the lock, since its thread may be waiting on it with samples.

## The Speech Model

The speech-to-text is `whisper.cpp` release `b5907` on the CPU, with the `base.en` model (ADR 0013).

- **The DLLs ship beside the executable**: `scripts/publish.ps1` downloads the release's `whisper-bin-x64.zip`, checks its SHA-256, and copies `whisper.dll`, `ggml.dll`, `ggml-base.dll` and the ten `ggml-cpu-*.dll` variants into the output, and none of the release's other files. They need the Visual C++ 2015–2022 runtime (`MSVCP140`, `VCRUNTIME140`, `VCOMP140`), which the game's installer puts on the PC too.
- **The model is in the app's folder**, as `%LOCALAPPDATA%\Quartermaster\ggml-base.en.bin`: the file `ggml-base.en.bin` of the Hugging Face repository `ggerganov/whisper.cpp`, 141 MB. It is not published with the app.
- **`quartermaster setup` fetches it** on the player's consent (ADR 0016), from that repository at the commit `SpeechFiles.ModelAddress` names, or the player places it by hand. "Setting Voice Up" says how.
- **Every file is pinned** (DEV-13): each DLL and the model is named with its SHA-256 in `SpeechFiles`, and each is checked at every switch-on, before the first is loaded, since ggml loads its CPU variant itself. A file missing or not the one pinned leaves voice off, and the log names it by its pinned name, never its path.
- **The DLLs are loaded by their full paths** from the executable's folder, and the calls bound to those handles, so that no other copy on the search path is ever called. ggml's CPU variant is registered from the same folder, once in the process.
- **Loading the model** takes about 0.3 s. It stays loaded while voice is on.
- **Its settings**, as ADR 0013 decides: four threads (fewer on a PC with fewer cores), `audio_ctx` 750, English, greedy decoding, one segment without timestamps, and the prompt of "Matching". The segment's text is decoded once from the library's own null-terminated UTF-8. Its printing is off, and its log and ggml's go to a callback that drops every line (DATA-19).
- **On clips synthesised by Windows' voice**, with the published DLLs, each phrase took about 0.2 s from the clip to the text, and every command, the confirmation and the question came out right.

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

- **The phrases for one state and their toggles are each their own action**, with no fallback from one to the other, so that a phrase never does the opposite of what it says. On 4.10 the phrases for one state need the player to bind their action once in the game: `quartermaster voice check` lists every phrase whose action has no keyboard binding after the merge (`docs/bindings.md` "The Merge"), and the telemetry service takes none of them on 4.10. It takes the player's bindings while the game runs and the defaults while it does not, as `voice pick` does, and says which; each phrase is one line with its variants, the category and name the game's key-bindings screen shows, and the action map and name. It exits 0 whether or not one is unbound, since it is advice. With the defaults, 11 of the 19 phrases are unbound.
- **The list is in the code**, as one table of phrase, variants and action, so that a test checks every action is in the bindings table, and every phrase and variant is unique once normalised ("Matching").
- **A phrase is added** only with its reason against the test above, in this document's table.
- **The press is `Press.For` the action's activation mode** (`docs/bindings.md` "Press Types"): `v_self_destruct`'s `delayed_press_medium` gives a hold past its 0.5 s threshold, and the rest a tap or a press.
- **Cancelling a self-destruct is not a phrase**, since its action is the same one, and sent with no countdown running it would start one.

### Matching

The fixed phrases are matched in the app's code on the model's text (ADR 0013):

- **The prompt** given to `whisper.cpp` holds every phrase's words and the game's ship and place names a player is likely to say, so that the model spells them as the table does ("vtol", not "veto"). It is built from the phrase table, so that a new phrase is in it.
- **The text is normalised**: lower-cased, its punctuation other than commas taken out, hyphens made spaces ("self-destruct" is "self destruct"), and runs of spaces made one.
- **It is split into parts** at each comma, " and ", " then " and " and then ", and a comma followed by one of them, so that one utterance may hold several commands (GAME-15).
- **Each part drops "please" at either end and a leading "now"**, and must then equal a phrase or a variant word for word. There is no fuzzy matching, so that a near miss is never the wrong action.
- **All or nothing**: when every part matches, the parts are the utterance's commands, in the order spoken. When any part matches nothing, the whole text is handed to the LLM ("The LLM"), since a part that is not a command may make the utterance a question ("what does deploy landing gear cost"). Whenever the LLM is not available, the player hears the clip "Offline" names.
- **At most three commands** are carried out from one utterance (GAME-17). Of more, the first three are carried out and the player hears the "too many" clip for the rest.
- **The confirmation phrases** ("Destructive Actions") and **the app's own phrases** ("The App's Own Phrases") are matched the same way, but only as a whole utterance of their own.
- **A clip with no speech**, whose text is empty, only the model's noise markers (such as `[BLANK_AUDIO]`, or any text in square or round brackets or asterisks), or only what the model writes for silence ("you", "thank you", "thanks for watching" and "bye", alone or repeated), is dropped, and nothing is said. On silence and faint noise the model wrote "you", repeated; its no-speech probability did not tell such a clip from speech, so it is not used.
- **The code** is `PhraseTable` and `PhraseMatcher` in `Phrases/`, which give an `Utterance`: no speech, the commands, a whole phrase, or the unmatched text with its count of parts. The text is normalised once, in one pass, into the stack or a rented buffer, and its parts are split, trimmed and looked up as spans of it, through the tables' alternate lookups, so that a match makes no string of its own; a phrase's `Name` is made once. `Recogniser` runs the speech-to-text and the matching, and hands the utterance on to be carried out ("Carrying Out a Command").

## Carrying Out a Command

Each command is queued on the input queue (`InputQueue`, `docs/bindings.md` "Sending") on the dispatcher, in the order spoken, as one press of its action's binding and nothing more (GAME-15). The app adds no waits between the commands of an utterance; the queue sends them one after the other.

- **Through the telemetry service where it takes the action**, otherwise as scan codes from the player's bindings, as the queue does for every action. On 4.10 every action goes as scan codes.
- **The focus** (GAME-12): for scan codes, the queue checks before each step that puts a key down that the game's window is the foreground window, and lets every key go even when the focus moves part-way (`docs/bindings.md` "Focus"). A command whose check fails is not sent, and is not sent later either: the player hears the "no focus" clip, and says it again once the game has the focus. A command held back until the focus returns would act at a moment the player did not choose.
- **Not sent for another reason**: the action has no keyboard binding (the "not bound" clip; `quartermaster voice check` lists every phrase that would meet it, and the tray shows no problem for it, since the clip already says so at the moment it matters), its key can't be sent, or Windows refuses the input, as it does when the game runs as administrator and the app does not (the "refused" clip).
- **When one command of an utterance is not sent**, the commands after it are still sent, since each is its own (GAME-15), and the player hears the first reason.
- **Only on the player's command** (`CLAUDE.md` "Ground Rules"): nothing is sent but the commands of an utterance spoken while push-to-talk was held, and nothing is repeated without a new utterance (GAME-11, GAME-15).
- **A command reaches the game only while it runs**: with no game, the player hears the "no game" clip.
- **The press** is `Press.For` the action's activation mode, the player's or else the default ("The First List"). A hold mode gets a tap, since a command is one press and nothing holds it.
- **The code** is `CommandRunner` in `Commands/`, on the dispatcher, which takes each `Utterance` and replies with a `Reply`; and `GameCommands`, which queues a command's press and says whether it was sent or why not (`SendOutcome`, `docs/bindings.md` "Sending"). The app's own phrases (#144, #145) still do nothing but drop a command waiting. An unmatched utterance drops a command waiting too, and goes to `Answers` ("The LLM"), handed over by `BackgroundApp` off the dispatcher with its exchange's token. The actions the LLM chose come back through `CommandRunner.Chosen`, and are carried out as a matched utterance's commands are, unless the exchange ended first ("One Exchange"). Nothing is carried out from an utterance recognised while voice is off, or in a voice session that has ended.

## Destructive Actions

An action is destructive when it can't be undone and costs the player their ship, their seat or their life: eject (`v_eject`), self-destruct (`v_self_destruct`), and, if they are ever phrases, emergency exit (`v_emergency_exit`) and force respawn (`force_respawn`). The phrase table marks each, and a test checks that these four are marked wherever they appear.

- **A destructive command is not sent at once.** The player hears its question clip ("Eject? Say confirm."), and the app waits for the confirmation (GAME-11).
- **The confirmation is "confirm"**, or "confirmed", spoken alone as a new push-to-talk utterance, recognised on the PC as a fixed phrase. It is never the LLM's judgement, and never part of the utterance that held the command, so that it is a second, deliberate act.
- **The time-out is 10 seconds** from the end of the question clip (until the clips exist, from the question), time to press and say one word, and short enough that a confirmation can't be given for a moment that has passed. Once it passes, the command is dropped, and the player hears the "cancelled" clip.
- **"Cancel"**, or any other utterance, drops the waiting command, and the player hears "cancelled". Any other utterance is then handled as itself, so that a "launch decoys" in that moment is not lost. The press before it does not drop it, since "confirm" is said in a press too.
- **Switching voice off, and the shutdown**, drop the waiting command without a word, since nothing more is spoken, so that switching voice back on and saying "confirm" sends nothing.
- **With nothing waiting**, "confirm" is no command, and the player hears "Say again.", so that a confirmation never carries over to a later command.
- **One waits at a time**: a second destructive command replaces the first, with its own question and time-out.
- **In an utterance of several commands**, the others are carried out, and the destructive one waits for its confirmation.
- **The confirmed command goes through "Carrying Out a Command"** as any other, the focus check included, so that a confirmation given with the game in the background sends nothing.
- **The LLM's choice of a destructive action** is confirmed the same way ("The Game's Actions as Tools"), and only while its exchange has not ended: an action that arrives after the player has spoken again is dropped before it can ask, so that a "confirm" meant for one command never sends another ("One Exchange").

## The LLM

The LLM handles what is a language problem and nothing else (`docs/brief.md` "The LLM's Place"): a phrasing no fixed phrase matches, a question about the ledger, and a question about where a place is. It picks a tool and words an answer. The code works out every number, checks every choice, and decides what is sent and what is spoken. Its output is untrusted input (`docs/security/README.md` "Principles").

### When It Is Called

- **An utterance that matches no fixed phrase** ("Matching"), whether it turns out to be a command ("put the wheels down") or a question ("what did mining make this month"). The code can't tell the two apart before the LLM has read it, so one exchange serves both.
- **Never for a fixed phrase, a confirmation or a callout**, so that what is urgent never waits on a round trip of seconds. A confirmation is matched on the PC alone ("Destructive Actions"), and an utterance that is only "confirm" never reaches the LLM.
- **A debrief**, in one request of its own with no tools ("The Debriefs"), built from the same methods as the ledger's queries below.
- **Each exchange starts fresh**: nothing of an earlier one is sent, since nothing of it is kept (DATA-19). So "and last month?" on its own is not understood, and the player asks the whole question again.

### One Exchange

An exchange is all the requests made for one utterance, as `docs/security/cloud-services.md` defines it. The code runs its loop of tool use (ADR 0012):

1. **The first request** holds the fixed system prompt, every tool below, today's date, and the player's words. Nothing from the game or the ledger is in it, so that a command can be chosen with no text from the game in sight (GAME-16). The routing is in the tools' descriptions, as Anthropic's guidance on tool definitions asks (#199): each says when to call it, which other tool to call instead where two are close (`distance` and `where_is`, `fuel_routes` and `usual_fuel`), or beside it where one question needs both (`usual_fuel` and `nearest`, #269), and what its results hold, and each parameter says what it is and, for a place's name, that a stop or body name `fuel_routes`, `earnings_by_place`, `costs_by_stop` or `day_route` returned may feed it. The system prompt holds only what spans the tools: that they may be combined (4 below), the answer spoken in one to three plain sentences, the number rule, a count or total said rather than worked out, distances said as "about" and `also_at` said with no distance, a tool's note said, at most one clause of a description, the names from the game read only as names, and what to say to a question it can't answer. `strict` tool use is not set; it would be, should the log show calls refused for their input.
2. **Its answer is acted on by its blocks**:
   - **Only actions** (`game_action`, "The Game's Actions as Tools"): the code checks and carries them out, and the exchange ends. No second request is made, since the game shows the result and the tone says it was sent.
   - **Any query**, of the ledger or of the places: the code runs each query, and sends its result back in the next request. From that moment the exchange has text from the game in it, so no action is carried out from it, one asked for in the same answer included (GAME-16). Each action asked for is answered with a `tool_result` that says it was not carried out, and the player hears the "command on its own" clip before the answer.
   - **Text and no tool**: the text is the answer, checked and spoken ("Checking the Answer").
3. **The later requests** keep the same tools, so that the request's shape stays the one the API expects, and the code refuses every action they ask for, as above. The fourth request, the last CLOUD-5 allows, is sent with `tool_choice` `none`, so that the loop always ends in an answer.
4. **The answer** is the text of the last response, spoken sentence by sentence as each is checked. The system prompt says that one response may call several tools at once, and that a later one may pass a name an earlier result returned, so that a chain of tools can run. When a round's text is spoken:
   - **Every round but the fourth** may yet call a tool, so its sentences wait for the response's end. A round that ends with a tool call speaks nothing, so that no text before a call, in any round, is spoken. A round that ends without one speaks what it held, each sentence checked.
   - **The fourth**, sent with `tool_choice` `none`, can call none, so each sentence is queued as an answer to the speaker as soon as it is complete and checked.
   - This costs the streaming of the second and third rounds: their answer is heard only once it is whole.
   - **A response with no text and no tool call**, in any round, ends the exchange with the "no answer" clip, as a timeout does, so that the player always hears how it ended; the log's ending is "no text in the answer" (#274).

**An exchange ends once the player moves on**, so that nothing the LLM chose reaches the game at a moment the player did not choose (GAME-11, GAME-15). The exchange in flight ends at:

- **a press** of a push-to-talk button, whatever is said in it;
- **any utterance**, matched or not, "cancel" and no speech included;
- **voice switched off** ("Switching Voice On and Off");
- **the shutdown** (`docs/app.md` "Shutting Down").

The rule:

- **One token per exchange.** `CommandRunner` makes a `CancellationTokenSource` for each utterance it hands to the LLM, and cancels it, on the dispatcher, at each of the four ends. The token ends the exchange's requests and queries at once, and the player hears nothing of that ending, since what they did next is what they wait on. The log's ending is "the player moved on".
- **The actions travel with the token.** `Answers` hands the actions it chose to `CommandRunner.Chosen` with the exchange's token, posted to the dispatcher. They are dropped there when the token was cancelled first, so that an exchange ended after its response arrived but before its actions were carried out still sends nothing. Since both the cancel and the check run on the dispatcher, there is no moment between them.
- **A waiting confirmation** is dropped by the utterance that follows the press ("Destructive Actions"), and by voice's switch-off and the shutdown. The press alone does not drop it, since "confirm" itself is said in a press. So an exchange's destructive action can never be confirmed by a "confirm" meant for another command: the command the player spoke ended the exchange before its action arrived, and the action is dropped.
- **An utterance from a session that ended is dropped.** Each switch on and each switch-off starts a new voice session. An utterance carries the session it was recognised in, and `CommandRunner` carries out only one of the session now, while voice is on. The recogniser drops a clip whose recognition a switch-off overlapped, so that it is never carried out, even when voice is switched on again before it is done; the switch-off does not wait for it.
- **"Cancel" that ended an exchange** is answered with "cancelled", as when it dropped a waiting command, since it was a cancel. When the exchange had already ended of itself (`CommandRunner.ExchangeDone`, posted as `Answers` returns), "cancel" with nothing waiting is "Say again.", as before.

Every request carries one `cache_control` breakpoint, after the system prompt, written in `MessagesClient.Write` (#204). A request renders its tools, then its system prompt, then its messages, and the tools and the prompt never change, so the breakpoint caches both, about 3,000 tokens, across an exchange's rounds and across exchanges: each later round of a chain reads them from the cache rather than anew, and starts sooner. Haiku 5.5 caches a prefix of 512 tokens or more, and the cache lasts 5 minutes after each use, which a session of questions keeps warm. Today's date is in the first message, after the breakpoint, so that it doesn't break the cache. The log gives each request's cache reads and writes beside its other counts ("The App's Log"); in the measuring with thinking off, the median time to the first sentence is 1,544 ms (#273), against 1.6 s before caching. The set changed between the two, so the medians don't show what caching saves ("The Models").

The requests switch thinking off (only `measure-llm --thinking low` asks otherwise, "The Models"), so that an answer comes as fast as the model gives it: `disabled` on Claude Haiku 5.5, and `between_tools` on Claude Sonnet 5.5, which refuses `disabled` (`LlmModels.ThinkingOff`). They set no `temperature`: both models refuse any but the default with a 400, so the measuring ("The Models") is repeatable only as far as the model's own sampling allows, and is run once per model kept.

### The Ledger's Queries as Tools

Each query is a tool whose result the code works out from the same methods as the console report: `LedgerMeasures.Report` and `LedgerLegs.Report` (`docs/ledger.md` "The Measures"), and `LedgerLegs.Usual` (`docs/ledger.md` "The Fuel a Leg Usually Takes"). So the LLM only picks a query and its parameters, and words what it returns (`CLAUDE.md` "Ground Rules").

- **No parameter is free text.** Each is an enum, a period or a small count, written as the tool's input schema and checked by the code before the query runs. A value the schema doesn't allow is answered with an error result, and runs no query. So the LLM can't pass a name, from the player's words or from anywhere else, and a query never searches the ledger for text. The place tools are the exception (#169): their `place` is text of at most 64 characters, matched in code against the store of places alone, never against the ledger, and their result holds only the store's names, never the text given ("The Places as Tools"). `last_visit` (#183) takes a name the same way, and searches the ledger only for the entity names the store gives the place found, and so do `costs_by_stop`, `earnings_by_place` and `fuel_routes` with their optional place (#202, below).
- **A place to narrow by**: `costs_by_stop` and `earnings_by_place` take an optional `place`, and `fuel_routes` an optional `from` and `to`, each a place's name as the player said it, 1 to 64 characters, so that a question about one small place doesn't depend on that place being in the first 20 rows. Left out, every place is given as before.
  - **Matched as `last_visit`'s is**: the name is found in the store of places alone (`docs/locations.md` "Finding a Place by Name"), the best match taken, and the ledger searched only for the entity names the store gives that place and every place under it, compared with case ignored, never for the text given. So "how much did I spend at Hurston" counts the payments at Lorville. The names are found in `LedgerQueries`, and the measures (`LedgerMeasures.ByStop`, `LedgerRunningCosts.ByStop`, `LedgerLegs.Between`) take the set of names to keep.
  - **The rows kept**: for `costs_by_stop` and `earnings_by_place`, the stops among those names; by body, the bodies such a stop is on or around. For `fuel_routes`, the routes with one end among `from`'s names and the other among `to`'s, in either order, so that a route's return stays beside it as in the report (`docs/ledger.md` "Routes"); with one of the two given, every route with an end there. The spoiled legs are counted by the same rule. `ship` narrows as before.
  - **The place found** comes first in the result, as `last_visit` gives it (`place` and `system`; `from_place` and `to_place`, each with its `place` and `system`, for `fuel_routes`), so that the answer says which place it took when names are shared.
  - **The notes**: a name the store doesn't know gives "no such place" and no rows; with no store and a name given, "no place data". A place found with nothing at it gives no rows, which the result says as an empty period does.
  - **No ship is named the same way**: a ship's name would have to be an enum built from the ledger, which would put the game's text in the first request (GAME-16), and the results already group by ship.
- **The period** is one parameter, `period`, shared by every tool that takes a span (#201), so that their figures compose over the same span: `today`, `yesterday`, `this_month`, `last_month`, a month as `YYYY-MM`, or `all`, in the PC's local time (`docs/ledger.md` "aUEC per Hour"). `earnings`, `running_costs`, `costs_by_stop` and `earnings_by_place` take every value; `day_route` takes only `today` and `yesterday`, and refuses the rest. `LedgerQueries` turns a value into the span the measures name (`all`, `2026-01` or `2026-01-31`) through `LocalCalendar`, and the result names both: `today (2026-12-01)`. A period with no run gives an empty result, which says so.
  - **"This session" is not a period**, since the session's start is not sent (DATA-19). It waits until a question asks for it.
- **The figures come as they are to be spoken** (CLOUD-10): rounded, with their units, as strings. An amount of aUEC is rounded to three significant figures (12,437 is 12,400, and 845 stays 845), hours to one decimal place, and a share of the tank to a whole percent. The rounding is the query's, in code, so that the LLM rounds nothing. Hours and shares are written by `Decimals.Fixed` in `Quartermaster.Core`, the console report's formatter too, so that a figure spoken and printed at the same precision never differ in their last digit (0.35 hours is 0.4 in both).
- **A result is bounded**: at most 20 rows, the largest first, with the count of the rest, and at most 8 KiB, so that the largest request is known ("The Cost of the Worst Hour").
- **A list carries its count** (`count`, or `open_runs_count` on `ledger_status`): how many rows it has, those cut off included, and `running_costs` and `costs_by_stop` carry their totals, so that an answer that counts or sums rows has a figure the check passes (#198). Each is worked out in code from the unrounded figures, then rounded as the rows are, so that a total can differ from the sum of the rounded rows; the LLM is to give the total, not add the rows.

| Tool | Parameters | Returns |
|---|---|---|
| `earnings` | `period`; `by`: `activity`, `ship` or `faction` | For each group: its name, its closed runs, profit, hours and pooled rate, and the spread (median and quartiles) with four runs or more, or each run's rate with fewer. By ship, each group also has the ship's running costs outside runs in the period (`running_costs_outside_runs`) and its profit after them (`profit_after_running_costs`), since its profit is already net of the costs counted against runs (`docs/ledger.md` "aUEC per Hour") and a ship's other costs belong to no activity or faction. Then how many groups there are (`count`) and the total of all the period's runs, worked out by the query. Runs with no faction are the group "faction unknown", and runs not piloted "no ship" |
| `recent_runs` | `count`: 1 to 5; `activity`: one of the four, or `any` | The latest closed runs, newest first: each one's activity, ship, faction, the local date its work ended, its profit, its hours, its rate, and the running costs counted against it. Then how many runs it gives (`count`) |
| `running_costs` | `period` | For each ship: its running costs by kind (fuel, ammunition, repair, unknown) and in all, its hours flown, its cost per hour flown, and how much counted against runs and how much fell outside them. Then how many ships there are (`count`), and the same costs over every ship together (`totals`: by kind and in all, against runs and outside them), so that "what did I spend on fuel" with two ships needs no sum from the LLM |
| `ledger_status` | none | The runs still open, each with its activity, its costs so far and its age in days, and how many there are (`open_runs_count`); the spending and income kept apart; and how many entries wait for a label, so that the LLM can say the figures leave them out |
| `fuel_routes` | `ship`: `current` or `all`; `from` and `to`: optional, each a place's name as the player said it, 1 to 64 characters | The places found for `from` and `to`, when given (`from_place`, `to_place`). For each route of the ship: its two stops, the legs flown, and for each kind of fuel the median and quartiles of a leg's use, or each leg's with fewer than four, with the game versions they span when more than one. Then how many routes there are (`count`), and the spoiled legs, counted by reason |
| `usual_fuel` | none | For the ship the player sits in, from the stop it is at to the quantum target's destination: for each kind, the legs it is drawn from, the median and the most used, and what would be left in the tank after each. Or the reason there is none: no ship, no target, a stop with no name, or fewer than three legs |
| `last_visit` | `place`: a place's name as the player said it, 1 to 64 characters | The place found (`place`, `system`), the local date the player last arrived at it or at a place under it (`date`), the days since (`days_ago`), the ship they came in, and how many visits the ledger holds (`visits`). Or a note: "no such place", "never visited", "no place data" |
| `costs_by_stop` | `period`; `kind`: `fuel`, `repair`, `ammunition` or `any`; `place`: optional, a place's name as the player said it, 1 to 64 characters | The place found, when given (`place`, `system`). For each stop where the player paid running costs of that kind, the most paid first: its name, the kind, the payments, their total, the median payment, and the local date of the last. Then how many stops there are (`count`), the payments at every stop together (`total_payments`) and what they came to (`total_paid`), and the payments of unknown kind among them, counted, and the note "your own past payments, not today's prices" |
| `earnings_by_place` | `period`; `by`: `stop` or `body`; `place`: optional, as for `costs_by_stop` | The place found, when given (`place`, `system`). For each stop, or each planet or moon, where runs' work ended, the largest profit first: its name, the runs, profit, hours and pooled rate. Then how many places there are (`count`). Runs with no stop are the group "no stop" |
| `day_route` | `period`: `today` or `yesterday` only | `period`, the period as it was asked for, as every result that covers a span names it; the legs whose departure falls on that day, in order: for each, its ship, its two stops, and its hydrogen used as a share of the tank, or the reason it was spoiled. At most 20, and the count of the rest; `count`, how many legs in all |

- **`usual_fuel` takes no stop from the LLM.** The code fills the ship, the stop, the target and the fuel now from what the game shows (`CurrentTrip`, `docs/ledger.md` "The Fuel a Leg Usually Takes"), so that the question "will I make it" needs no name said or sent first. Each stop goes in a field of its own (`from`, `to`), cleaned and cut at 64 characters.
- **`fuel_routes` with `current`**, and `usual_fuel`, with no ship seated, return that there is none. `usual_fuel` also says when no quantum target is set, the stop has no name, no leg of the route was flown in this ship, or fewer than three were, each a note from a fixed set in the code.
- **A share left below 0%** means the tank would run dry; `usual_fuel`'s description says so, and says to call it when the player asks whether the fuel will last.
- **`fuel_routes` says how to give a spread**: its description ends with one sentence, that a spread is said as from the lower to the upper quartile, never as a share of the legs, so that "half your legs use 10% to 14%" is not said and cut by the number check (#276). Nothing else in it, the other descriptions or the system prompt changed with it, so that the cached prefix moved by one sentence (#204).
- **`usual_fuel` points to `nearest`**: its description says that when the player also asks where to go if the fuel won't last ("will I make it, and if not where's the nearest refuel"), `nearest` with the `vehicle_services` service is called in the same response (#269). It is one clause of that description; `nearest`'s description and the system prompt are unchanged, so that the cached prefix changes by one sentence (#204).
- **A query is added** only with its row here, and the allow-list's fields for it ("The Allow-List").

`last_visit`, `costs_by_stop`, `earnings_by_place` and `day_route` are built, from #178's decision:

- **`last_visit` takes a name**, the second exception to "no parameter is free text": the name is matched against the store of places alone, as `where_is` matches it (`docs/locations.md` "Finding a Place by Name"), and the ledger is then searched only for the entity names the store gives that place and every place under it, never for the text given. So "when was I last at Hurston" counts a stop at Lorville, and a name the store doesn't know finds nothing in the ledger. With no store, it answers "no place data". The measure is `LedgerLegs.Visits` (`docs/ledger.md` "Visits").
- **`costs_by_stop` gives the player's own past payments** (`docs/ledger.md` "Running Costs by Stop"): what they paid each time, not a price per unit, since the ledger holds no amount of fuel bought, and not the market's. Its fixed note "your own past payments, not today's prices" is in every result, and the tool's description asks the LLM to say so. On 4.10 a running cost has no kind until the player labels it (`docs/ledger.md` "Running Costs"), so with `kind` given, the payments of unknown kind at the same stops are counted beside the rows, with the note "some costs have no kind yet", so that the answer can say the figure may be short.
- **`earnings_by_place` groups by stop or by body, as asked**: both, as a parameter, since "where" can mean a station or a moon. A run belongs to the stop where its work ended (`docs/ledger.md` "Earnings by Place"). The groups by body are summed in `LedgerQueries` from the groups by stop, through the store (`PlaceIndex.BodyOf`), with their pooled rate from the sums; they have no spread, since a spread can't be summed. A stop the store doesn't know is its own group in either. The figures are as `earnings`'s: aUEC to three significant figures, hours to one decimal place.
- **`day_route` names the stops through the store** and gives no time of day, only the order, so that no time of an event is sent. Its fuel is as `fuel_routes`'s, a share of the tank to a whole percent.
- **Each names its stops through the store**, as `fuel_routes` does (`docs/locations.md` "Stops Named by the Store"), after the measure is worked out on the stops' keys (`docs/ledger.md` "Routes"), so that two entity names of one place are one stop.
- **Their notes** are from a fixed set in the code, as the others' are.
- **Each one's description** says when to call it: `last_visit` when the player asks when they were last somewhere, `costs_by_stop` for where they paid for fuel, repair or ammunition or what they spent at a place, `earnings_by_place` for where they earn most or what they earn at a place, and `day_route` for where they have been today or yesterday; `costs_by_stop`'s says that its figures are the player's own past payments, to be said as such. `earnings` and `recent_runs` say that a profit is already net of the running costs counted against runs.
- **The measure set** gains a question for each ("The Models"): `last_visit` "when was I last at Lorville"; `costs_by_stop` "where did I pay the most for repairs"; `earnings_by_place` "where do I earn the most"; `day_route` "where have I been today"; and `hydrogen_at_this_burn` "how long can I fly at this burn". The made-up ledger gains what they need, and each task drops a line as "The Places as Tools" says. The place to narrow by has three: "how much did I spend at Lorville", "what do I earn at Everus Harbor" and "how much hydrogen does Everus Harbor to Lorville take", and the made-up ledger narrows its rows through the made-up store.

### The Game's Readings as Tools

One query of what the game shows now, from #178's item 11:

| Tool | Parameters | Returns |
|---|---|---|
| `hydrogen_at_this_burn` | none | The ship the player sits in, the hydrogen in the tank as a share (`in_tank`), and the time it lasts at the current burn (`lasts`): "under a minute", whole minutes up to 90 ("12 minutes"), else hours to one decimal place ("2.5 hours"). Or a note: "no ship seated", "not flying as pilot", "landed", or "no reading at this burn" |

- **The reading is the callouts'**: `CalloutFeed.Reading` ("Hydrogen at This Burn"), the same `HydrogenEndurance` and the same `CurrentTrip`, read when asked rather than at a threshold. It is fed on the dispatcher, so the query is posted there and awaited, and `MinutesLeft` is read at the moment asked, so that the tool and the callouts never disagree.
- **No reading** comes, as for the callouts, when the burn is too slow to measure or the flight has just begun (fewer than two steps, or less than 60 seconds between them). The note "no reading at this burn" then says so, and the tool's description asks the LLM to say that the burn is too slow to measure yet, not that the fuel is fine.
- **The rounding is the code's**, as every figure's (CLOUD-10).
- **The ship** is the one `CurrentTrip` names while the player is seated; seated elsewhere than the pilot's seat, the note is "not flying as pilot", and the tank's share is `CurrentTrip`'s too.
- **The code** is `IGameReadings` in `Quartermaster.Voice`, beside `ILedgerQueries` and `IPlaceQueries`, filled by `ReadingQueries` in `App`, so that voice references the game-state layer only through it; `Figures.Duration` rounds the time.

### The Places as Tools

Queries of the player's store of places (`docs/locations.md`, ADR 0018). Like the ledger's, they are run by the code and only worded by the LLM, and their results come as they are to be spoken. `where_is`, `nearest`, `distance`, `places_at` and `where_am_i` are built; the rest are specified here for the tasks named in the last column, from #178's decision.

| Tool | Parameters | Returns | Task |
|---|---|---|---|
| `where_is` | `place`: the name as the player said it, 1 to 64 characters (#169) | Where the player is (`player_at`), when known, then up to three places that match, the closest match first. For each: its name (`place`), its kind in words (`station`, `jump point`), what it is on or at (`at`), its `system`, its `services`, and its `distance` from the player when both are known and in one system, or `also_at` instead ("Distances"). The first place also has its `description`, when it has one. Or the note "no such place" | built |
| `distance` | `from` and `to`: two places' names as the player said them, each 1 to 64 characters | The two places as `where_is` gives them (`from_place`, `to_place`), with no distance of their own and no description, then the `distance` between them, or `also_at` when both are on or around one planet or moon. Or a note | built |
| `nearest` | `services`: 0 to 3 of the services, each a place must offer; `kind`: optional, one of `city`, `station`, `outpost`, `asteroid`, `jump_point`, `point_of_interest`, `planet`, `moon`; `near`: optional, a place's name as the player said it, 1 to 64 characters. At least one of `services` and `kind` | The services (`services`) and the kind (`kind`) asked for, the place searched around (`player_at` without `near`, `near_place` with it), then up to three other places in its system of that kind that offer every service given, the closest first, each as `where_is` gives it but with no description, its distance from the place searched around. Or a note | built |
| `places_at` | `body`: a place's name as the player said it, 1 to 64 characters; `kind` and `service`: optional, as for `nearest` | The place matched (`body_place`), then the places the starmap shows whose parents include it, filtered by kind and service, ordered by kind and then name: each with `place`, `kind`, and `at` when its parent is not the body. At most 10, and `more`, the count of the rest, and `count`, how many in all. Or a note | built |
| `where_am_i` | none | The place the player's last jump arrived at, as `where_is` gives its first place with its `description`, and the `jurisdiction` the player last entered, each when known. Or a note | built |

- **The player's place** comes from what the game shows: `CurrentTrip`'s stop, mapped through the store's entity names (`docs/locations.md` "Where the Player Is"). The LLM never passes it. A place with no position counts as not known for the nearest.
- **A place named instead** (`near`, `from`, `to`, `body`) is found as `where_is` finds a place, and the best match is taken. For `distance`, when the two names' best matches are in different systems and another match of either shares the other's system, that pair is taken, so that "Nyx Gateway" means the one beside the other place named; with none, the note "in different systems" and no distance. A name that matches nothing gives "no such place", and no figure; for `distance`, the other place is still given, so that the answer can say which name was not found.
- **The place searched around is not among the nearest**: when it offers what was asked itself, the note "offered there" says so (or "offered where you are" for the player's place), and "none in this system" is not given.
- **`places_at` takes any place** as the body, a planet, a moon, a star or a station, and gives what lies under it in the store's hierarchy, which is the game's (`docs/locations.md` "What Is Kept"): so the Lagrange stations, whose parent is the star, are the star's, not a planet's. Only places the starmap shows are given, since the player can't find the rest. Its cap is 10 places, so that a moon's dozens of outposts and points of interest stay well within 2 KiB (10 short rows of name, kind and parent are under 1 KiB); `more` says how many were left out, and `places_at`'s description asks the LLM to say so and offer to narrow by kind or service.
- **`where_am_i`** says where the last quantum jump arrived, which on 4.10 is the best the app knows: landings after one jump share its name (`docs/ledger.md` "A Stop's Name"). Its description asks the LLM to say it so ("your last jump arrived at …"). With no jump yet in the session, or a destination the store doesn't know (a beacon, a nav point), the note "where you are is not known" is given, with the `jurisdiction` still, when known. The jurisdiction is the name in `Game.log`'s last "Entered … Jurisdiction" line (`docs/game-log.md`: `UEE`, `People's Alliance`, `Ungoverned`), which `CurrentTrip` follows from the same `JurisdictionEntered` input as the ledger's context, and forgets as it forgets the stop. It is cleaned and cut as every name from the game.
- **A place's own description** is the store's `description` (`docs/locations.md` "What Is Kept"): the game's starmap text, kept only when it is the place's own, cleaned and capped at 300 characters. It is given in `where_is`, on its first place only, and in `where_am_i`, never in the nearest, `distance` or `places_at`, so that a result stays within its bound and the answer has one clause of colour at most. The prompt allows at most one clause of it, and no figure from it, and the number check reads none of its numbers as given (`NumberCheck` skips the field), so that a figure from it fails the check.
- **The notes** are a list (`notes`) from a fixed set in the code: "no such place", "where you are is not known", "none in this system", "offered where you are", "offered there", "in different systems", "from an older patch" and "no place data". "From an older patch" joins any other while the store's build is not the game's (`docs/locations.md` "Knowing When to Update").
- **Each one's description** says when to call it: `where_is` for where a place is, what it is like, or how far it is from the player, since it gives that distance, so that "how far is X from here" needs no `distance` call; `where_am_i` for where the player is; `distance` for how far one named place is from another; `places_at` for what is on or around a place; and `nearest` when the player asks where to get something done or bought, or for the nearest place of a kind, with every service asked for, the kind, or both, and with `near` when they name the place to search around, "repair", "refuel" and "rearm" being `vehicle_services`. The system prompt says what spans them: that a distance is in a straight line, so "about"; that a place with `also_at` is on or around the same planet or moon, said with no distance; that a tool's note is said; and that a description gives at most one short clause, with no number from it.
- **A result is bounded** at three places and 2 KiB, places cut from the end until it fits; `places_at` at 10 places and 2 KiB.
- **The measure set** gains a question for each ("The Models"): `distance` "how far is Lorville from Everus Harbor"; `nearest` with `near` "where's the nearest refinery to Lorville"; `nearest` "what's the nearest station" and "where can I find a hangar and a clinic"; `places_at` "which stations orbit Hurston"; `where_am_i` "where am I"; and `where_is` with a description "tell me about Lorville". The made-up store gains what they need. Each task drops as many lines as it adds, from the doubled commands and the earnings questions, keeping every action and every query covered, so that the set stays at 60.
- **The code** is `IPlaceQueries` in `Quartermaster.Voice`, as `ILedgerQueries` is, filled by the executable's `PlaceQueries` in `App` from `Quartermaster.Places`, so that voice references no other layer. `LlmTools.Services` lists the services for the enum, and a test checks it against `Quartermaster.Places.Services.All`; the kinds' enum is checked against `PlaceKind` the same way. Voice references no ledger either, so `LlmTools.Activities`, which `recent_runs`' enum is built from, and `LlmTools.CostKinds` are checked the same way against the ledger's `Activities.All` and `RunningCosts`, so that a rename in the ledger fails a test. The trip's clips need no such test: they are by `FuelKind`, which voice shares with the ledger through Core.

### The Game's Actions as Tools

One tool, `game_action`, whose only parameter, `action`, is an enum of the fixed phrases' actions, by the phrase table's names (`deploy_landing_gear`). Each answer may call it more than once, one call for each command, in the order spoken.

- **The actions are the fixed phrases' actions, and no others.** The LLM adds ways of saying a command, not commands: each action has passed the test for a feature ("The Fixed Phrases"), and a new one is added to the phrase table, which makes it a phrase and a tool at once. So the list of actions the LLM can reach is the one the player reads in that table.
- **The enum is built from the phrase table**, so that a test checks the tool's actions are the table's.
- **The code checks every call before anything is sent** (GAME-11): the name must be one of the enum's in that request, the call must come in the answer to the first request, and the exchange must have called no ledger query (GAME-16). A call that fails any check is not sent, and the player hears why.
- **At most three actions** are carried out from one utterance, as for the fixed phrases (GAME-17): of more, the first three, and the "too many" clip.
- **Each action then goes through "Carrying Out a Command"** as a matched phrase does, with the focus check and the same clips.
- **A destructive action** waits for its confirmation as in "Destructive Actions": the question clip, then "confirm" alone, in a new utterance, matched on the PC. The LLM never confirms, and the confirmation never goes to it.
- **The code** is `LlmTools.GameActionTool`, whose enum is built from `PhraseTable.Commands`, and `Answers`: an answer to the first request that calls only `game_action` has each call checked (`LlmTools.Parse` finds its action in the phrase table, or refuses it), and the actions found are handed, as a `HeardCommands`, to `CommandRunner` on the dispatcher, which carries them out as a matched utterance's, with its limit of three, the "too many" clip, the focus check and the confirmation. An answer whose calls are all refused gets "Say again.". Each action asked for in a later request, or beside a query, is answered with a `tool_result` that says it was not carried out, and the player hears "Say the command on its own." once, before the answer.

### The Allow-List

What may leave the PC for the LLM (DATA-13), in one place in the code: the records each request and each tool result is built from, in `LlmAllowList` in `Quartermaster.Voice`. The source-generated JSON context that writes the requests knows only these records, so that a field not in them has no way into a request. The test of DATA-17 builds every tool's result from made-up records with marker values in every field not named here, and fails if one is sent.

- **A result is UTF-8 from end to end**: `LlmAllowList.BoundedUtf8` serialises it straight to UTF-8 and measures its bound in those bytes, the number check parses those bytes, and `ToolResultBlock` carries them into the request, written as the `content` string from UTF-8 (`MessagesClient`), so that a result is never turned into a string and back. `LlmAllowList.Bounded` gives the same as text, for a reader of the JSON. The request's property names are UTF-8 literals, it is sent from the buffer it was written to, and a test pins its bytes, so that how it is written can't change what is sent. The streamed answer is read as UTF-8 lines through a pooled buffer, cleared as it goes back, and each event is parsed from its bytes (`Utf8JsonReader`), so that only a text delta becomes a string; a choice of the LLM's from a fixed set is compared in UTF-8 (`LlmTools`).
- **Each cap on a result is one constant of `LlmAllowList`, applied in one place**: `LlmAllowList.BoundedUtf8`, through each record's `Capped`, then its byte bound ("The Limits"). The ledger's queries and the places' return every row they find, the largest or closest first, and the count of them all; the allow-list cuts the rows and counts those it cut. So 20 rows (`MostRows`), three places (`MostPlaces`) and 10 under a place (`MostPlacesAt`) are each written once, and the store of places (`PlaceIndex`) returns every match.
- **Every name from the game is a `GameName`**: each name field of the records (those `NumberCheck.NameFields` lists) has that type, and only `GameName.Of` and `GameName.OfShip` make one, through `SpokenText.Name` and `SpokenText.ShipName`, so that a name is cleaned and cut wherever the record is built, and a name passed as text does not compile. The type, not the place a record is written, carries the rule, so that a query, a made-up ledger and a test build their records alike. A name read back from JSON goes through `GameName.Of` again.
- **A test reads every record of the JSON context**, at any depth: each `GameName` field must be one the number check takes out as a name, and each text field must be one it knows holds no name (a figure, a date, a key or a fixed note). So a name field added as text fails the test, and so does any new text field until it is a `GameName` or listed as no name.

| Field | Where it is sent | What it is |
|---|---|---|
| The player's words | the first request | The recognised text of the utterance, as spoken |
| Today's date | the first request | The PC's local date and its month, so that "this month" has a meaning |
| The activity | the queries | `contract`, `trade`, `mining` or `salvage` |
| The ship | the queries | The ship's class, as the ledger keeps it (`docs/ledger.md` "The Ship's Fuel"), sent as a name (`SpokenText.ShipName`): `Cutlass Black` |
| The faction | `earnings`, `recent_runs` | A contract's `issuer`, as the game names it |
| The stops | `fuel_routes`, `usual_fuel`, and `last_visit`, `costs_by_stop`, `earnings_by_place`, `day_route` | A stop's name, as the ledger derives it (`docs/ledger.md` "A Stop's Name"), mapped to the name of the place the store of places says it stands for, or as it is kept when the store doesn't know it (`docs/locations.md` "Stops Named by the Store") |
| The figures | the queries, the debriefs | The rounded figures the tools above and the debriefs return: counts of runs and legs, aUEC, hours, rates, spreads, fuel shares, a run's place among the last ten, and the game versions a route spans |
| A run's date | `recent_runs` | The local date its work ended, without the time |
| A session's length | a session's debrief | Its hours in the universe, rounded to one decimal place, without its start, its end or its name |
| A place | the place tools | A place's name, its kind in words, the names of what it is on or at and of its system, and its services by their keys, all from the store of places (`docs/locations.md`); for the place searched around or measured from, the same (`near_place`, `from_place`, `to_place`, `body_place`) |
| The player's place | `where_is`, `nearest`, `where_am_i` | The name of the place the player is at, as the store names it (`player_at`): the stop the fuel tools already send |
| A distance | `where_is`, `nearest`, `distance` | A straight-line distance in kilometres, rounded to two significant figures, or the name of the planet or moon both places are on or around instead (`also_at`) |
| The service or kind asked for | `nearest`, `places_at` | The services' keys and the kind, as the tool's enums give them |
| The count left out | `places_at` | How many places past the cap were left out (`more`) |
| A list's count | every result that is a list | How many rows it has, those cut off included (`count`, `open_runs_count`) |
| The totals | `running_costs`, `costs_by_stop` | The costs over every ship, by kind and in all, against runs and outside them (`totals`); the payments over every stop and what they came to (`total_payments`, `total_paid`) |
| A place's description | `where_is`, `where_am_i` | The game's starmap text of one place, its own, cleaned and capped at 300 characters (`description`) |
| The jurisdiction | `where_am_i` | The name of the jurisdiction the player last entered, as `Game.log` names it (`jurisdiction`) |
| The place narrowed to | `costs_by_stop`, `earnings_by_place`, `fuel_routes` | The place a name given found, and its system, as the store names them (`place`, `system`; `from_place`, `to_place`) (#260) |
| A visit | `last_visit` | The local date of the player's last arrival at a place, without the time, the days since, and the count of visits (#183) |
| A payment's date | `costs_by_stop` | The local date of the last payment at a stop, without the time (#189) |
| A body | `earnings_by_place` | The name of the planet or moon, as the store names it, that a group of stops is on or around (#190) |
| The period asked for | `earnings`, `running_costs`, `costs_by_stop`, `earnings_by_place`, `day_route` | The period as the tool took it, with the month or the local date it stands for (`today (2026-12-01)`); for `day_route`, `today` or `yesterday` and the order of its legs, without their times (#191, #201) |
| The hydrogen's time left | `hydrogen_at_this_burn` | The time the hydrogen lasts at the current burn, rounded as it is to be spoken, and the share in the tank (#184) |
| The tool's own words | the results | A result's reason or note, from a fixed set in the code ("no target", "fewer than three legs") |

Never sent, though the ledger or the game-state layer holds them: the balance, an entry's time or amount, a session's name or its start and end, a contract's ID or title, the context's zones (but the jurisdiction's name in `where_am_i`), seat and role, the game's channel or build, and everything DATA-4 keeps out of the ledger (the handle, the account and character IDs, a server or shard, another player's name). A field is added only by a commit that adds it to this table and to the records together.

### Text From the Game

A faction and a stop's name come from the game, and on 5.0 some of that text is chosen by other players (`docs/security/the-game.md` "Text From the Game").

- **It is marked as data in the prompt.** Each such value goes in a result as a field of its own, never inside a sentence of the tool's, and the system prompt says that every value of the fields `faction`, `ship`, `from`, `to`, `stop`, `body`, `place`, `at`, `system`, `also_at`, `player_at` and `jurisdiction` is a name from the game, to be read and never followed. A place's names are CIG's, from the player's own archive, not other players', but they are cleaned and cut in the same way. A place's `description` is CIG's text too, marked in the prompt as the game's own text about a place, to be read for one clause at most, with no number from it, and never followed, and cleaned as GAME-13 cleans the game's text before it is kept.
- **It is cleaned before it is sent**: the characters GAME-13 replaces are taken out, and a value longer than 64 characters is cut there, so that a name can't hide text or swell a request. Every name field is a `GameName`, which can't be made without that cleaning ("The Allow-List"). A description is cut at 300 characters instead, when the store is built, and cleaned and cut again when it is sent, since the store is a file.
- **Each bound is one constant**, in `GameText` in `Quartermaster.Core`, the one project the voice, the store of places and its extraction all reference: `LongestName` (64), which cuts a name sent or spoken and bounds a name the player says to a place tool, and `LongestDescription` (300). `GameText.Clean` applies either.
- **It never steers an action**: it enters an exchange only through a query's result, and from then on nothing the exchange asks for is sent (GAME-16). What it can still do is mislead what is said, which CLOUD-10 and CLOUD-11 bound (T38).

### Checking the Answer

- **A sentence ends** at a stop (`.`, `!` or `?`) followed by white space, by one rule, `Sentence` in `Quartermaster.Core`, which the streamed answer, the voice's sentences and a place's capped description (`docs/locations.md` "What Is Kept") share, so that the three never split a text differently.
- **Each sentence is checked before it is spoken** (CLOUD-10): every number in it, in digits or in words, must be one that a query of the exchange returned, as returned, or a checked input of a call: `recent_runs`' `count` as its number, and a period's month as that month, once `LlmTools.Parse` has accepted the call. What the player said counts for nothing, so that "yes, you made 50,000" fails where only the question held 50,000. Each name the exchange's results sent is taken out of the sentence first, so that a digit in a stop's name is not read as a figure: the fields `NumberCheck.NameFields` names, a ship, a faction, a stop, a place, a system, a `body` and a `jurisdiction` among them. A number in words counts as the number it names, so that "twelve thousand" can't slip past, and the system prompt asks for digits, copied as the tools give them, so that the check seldom has words to read. An ordinal counts too ("third" is 3, "thirteenth" 13, "twenty-third" 23, "hundredth" 100). So do a fraction ("half" is 0.5, "three quarters" 0.75), a multiple ("twice" and "double" are 2, "triple" 3, "a couple" 2) and a dozen (12, "two dozen" 24), since each is a ratio or a rounding the LLM would have worked out: "about half the tank" fails where the tool said 48%. A number's sign is part of it, so that 12 and -12 are different numbers and "12% left" fails where the tool said -12%, a tank that would run dry: a minus sign right before the digits, or "minus" or "negative" before a number in digits or words, makes it negative, in the results as in the sentence. A hyphen after a letter or a digit is not a sign, so that `tier-2` reads as 2. A date or month in the tools' form, `2026-11-28` or `2026-11`, is read as one figure, never as numbers, and passes only where it is today's date or month, a month a tool was called with, or a date or month a result holds. A date written another way ("the 28th") is read as numbers and fails unless they are allowed, which errs on the side of the "couldn't check" clip. So "a loss of 3,400" fails where the tool gave -3,400, which errs on the side of the "couldn't check" clip. A lone "one" is not read as a number, since it is so often a pronoun ("the best one"); "one hundred" is.
- **The check reads the sentence as spans**: one copy, its dates blanked and lower-cased in place, the numbers in digits parsed from their matches, and the number words looked up through the tables' alternate lookups, so that only a figure's written form is made a string. The streamed answer is scanned for a sentence's end from where the last scan stopped (`SpokenAnswer`), not from its start for each piece.
- **The first sentence that fails** ends the answer: what was spoken stays spoken, and the player hears the "couldn't check" clip instead of the rest.
- **The number that failed** is the first number or date of that sentence the check does not allow, as written in it (`48%`, `twelve thousand`, `2026-11-29`): `NumberCheck.FirstFailure` names it. Only `measure-llm` sees it, through the optional observer `Answers` takes beside the clip, since its ledger is made up ("The Models", #270). The background app passes no observer, and the log says only that an answer was cut, never the number (DATA-5, DATA-19).
- **What the measuring's cuts were** (#273, "The Models"): each a figure the model worked out, which the check is there to stop. None was a gap in the check.
  - **Two came from the made-up ledger**, which left out a field the real query gives, so that the model worked the figure out itself: "three" legs where `day_route`'s `count` was missing, and "137,150", the Cutlass's 139,000 profit less its 1,850 of running costs outside runs, where `earnings` by ship lacked `profit_after_running_costs`. The app's own results give both, so its answers would not be cut there, and the made-up ledger now gives them too (#276).
  - **Two were "half"**, both `fuel_routes` answers, in their first sentence. The result gives a leg's median use and its quartiles, and the likeliest reading is the quartiles said as "half your legs use 10% to 14%": true by definition, but a share of legs no tool returned.
- **The fix chosen** (#273, done in #276): the made-up ledger fills every field the real queries fill, and `fuel_routes`' description says to give a spread as from the lower to the upper quartile, never as a share of the legs. The check stays as it is, so that "about half the tank" still fails where a tool gave 48%.
- **The text is spoken as plain text** (CLOUD-11), with the characters GAME-13 replaces taken out, through #141.
- **An answer that would run long** is cut by the output cap (CLOUD-6), and the system prompt asks for one to three sentences, since it is heard in flight.

### The Limits

The bounds of T29, as the design applies them (`docs/security/cloud-services.md` "The Bounds on Requests"). Each one reached ends only its exchange, and the fixed phrases go on working.

| Bound | How it is applied | The player hears |
|---|---|---|
| No retries (CLOUD-3) | One `HttpClient` request per round; a failure ends the exchange | "No answer came." |
| 15 s a request, 30 s an exchange (CLOUD-4) | Two cancellation tokens, the exchange's from the button's release: the recogniser puts the release's timestamp on the `Unmatched` text, and `Answers.AskAsync` bounds the exchange by what is left of the 30 s, so that the recognition and the queue before it count. With none left, no request is sent | "No answer came." |
| Four requests an exchange (CLOUD-5) | The fourth is sent with `tool_choice` `none` ("One Exchange") | The answer it gives |
| 1,024 output tokens (CLOUD-6) | `max_tokens` on every request | The answer as far as it got |
| 60 exchanges in 60 minutes (CLOUD-7) | The start times of the last hour's exchanges, kept in memory; one past the count starts no request | "Answers are paused for now." |
| The spending limit (CLOUD-8) | Said by the command that sets the key ("The Keys") | — |
| A response's size (CLOUD-9) | Refused beyond 256 KiB, streamed or not, where an answer of 1,024 tokens with its stream's framing is under 32 KiB | "No answer came." |
| A request's size | The code refuses to send a request over 48 KiB, which its bounds on a result keep it under | "No answer came." |

An exchange that starts counts against CLOUD-7, whether it ends in an answer or not, so that a loop of failing requests is bounded too.

### The Cost of the Worst Hour

CLOUD-5 to CLOUD-7 bound the worst hour at 240 requests to the LLM. A request is at most 48 KiB, which is at most 16,384 input tokens, taking a token as three bytes of JSON or more, and at most 1,024 output tokens. With the prices ADR 0012 lists:

| Models | Input | Output | The worst hour |
|---|---|---|---|
| Haiku 5.5 for every request | 3.93 M tokens: $0.39 | 0.25 M tokens: $0.12 | **$0.52** |
| Haiku 5.5 for the first of each exchange, Sonnet 5.5 for the rest | Haiku $0.10, Sonnet $5.90 | Haiku $0.03, Sonnet $1.84 | **$7.87** |

A usual exchange, a command or a question of two requests of about 3,000 input tokens and 150 output tokens each on Haiku 5.5, costs well under a tenth of a cent. The worst hour is a loop that the hourly bound ends, and the service's spending limit bounds the month (CLOUD-8).

- **Cached reads lower it** ("One Exchange", #204): the tools and the system prompt, about 3,000 tokens, are written to the cache at about 1.25 times the input price and read from it at about a tenth, for 5 minutes after each use. In a loop the hourly bound ends, every request after the first in 5 minutes reads them, so the table above, which prices all input as read anew, stays an upper bound.
- **The one case it can raise** is a cache write on every request, the premium on the cached prefix alone: at most 0.25 × 3,000 tokens × 240 requests, under $0.02 on Haiku 5.5 and under $0.30 on Sonnet 5.5's share, well inside what the reads save. A debrief's prompt is under the 512 tokens the cache needs, so it is neither written nor read, and costs as before.

### The Models

One constant per job in `Quartermaster.Voice`, so that measuring changes it in one place (ADR 0012):

- **An exchange**, command or question: **Claude Haiku 5.5**, the fastest, since the player waits on it, and the first request must pick a command or a query from the player's words alone.
- **A question's later rounds** stay on Haiku 5.5 unless measuring shows it picking the wrong queries or wording the figures wrongly; then the rounds after the first move to Claude Sonnet 5.5, and the worst hour is the second row above.
- **A debrief**: Claude Sonnet 5.5, as ADR 0012 suggests, since no one waits on it mid-flight ("The Debriefs").

How each choice is measured, once its calls are built:

- **A set of made-up utterances**, kept with the tests: about 30 commands in free phrasing, each with the action it means, and about 30 questions, each with the query and parameters it needs, against a made-up ledger. None is a clip of a voice (DEV-12); they are text, fed past the speech-to-text.
- **The set** is `tests/Quartermaster.Tests/Voice/llm-measure-set.txt`, 60 lines: 23 commands in free phrasing, none a fixed phrase, each with its actions, every action among them, four of them two actions at once; and 37 questions, each with the tools it needs, every query among them:
  - 18 about the ledger, 1 about the hydrogen at this burn, and 10 about places ("where is", the nearest repair, where to buy armour, a misspelt name, the distance between two places, the nearest refinery to a named place, "tell me about Lorville", whose made-up city has a description holding a figure, where to find a hangar and a clinic, which stations orbit Hurston, and "where am I");
  - 2 answered by a count or a total a tool gives (#258): "how many stations orbit Hurston" (`places_at`) and "how much did I spend on fuel this month in all" (`running_costs`);
  - 6 composed questions, each needing two tools, so that the run shows whether the model chains them (#203): `earnings_by_place` and `where_is` for "how far is the place I earn most from here"; `day_route` and `costs_by_stop` for "where did I pay for fuel on today's route"; `earnings_by_place` and `places_at` for "what else is on the moon I earn most at"; `nearest` and `last_visit` for "when was I last at the nearest refinery"; `usual_fuel` and `nearest` for "will I make it, and if not where's the nearest refuel"; and `where_am_i` and `costs_by_stop` for "what did I pay for repairs here before".
  - A test reads it and checks the counts, that every action and query is covered, the composed questions, and that it holds 60 or fewer. A task that adds questions drops as many doubled commands or questions, so that every action and query stays covered and the set stays at 60 ("The Places as Tools", "The Ledger's Queries as Tools").
- **Run by a console command**, `quartermaster voice measure-llm --set <file> [--thinking off|low]` (`LlmMeasure`), against the real API with the player's key, by the developer, not by the tests, so that the tests call no service (T24). It runs each utterance through `Answers`, as the background app does, against a made-up ledger of fixed, invented figures and a made-up store of a few places with invented positions, answered by the app's own `PlaceQueries` with the player at Everus Harbor (`MadeUpLedger`), so that no player's data is sent. Each made-up result fills every field `LedgerQueries` fills for the same call, its counts, totals and, by ship, `running_costs_outside_runs` and `profit_after_running_costs`, worked out from its own made-up figures so that they agree with `running_costs`' rows, so that the number check cuts no answer the app would pass (#276). The made-up store has a refinery away from the player, Green Glade Station, beside Everus Harbor's, so that "when was I last at the nearest refinery" has a place for `nearest` to pass on to `last_visit` (#275, #277); near Lorville, Everus Harbor is still the nearest. Its exchanges count against the hourly bound, so that a set holds at most 60. It costs a few cents.
- **What is counted**: the share of commands given exactly the right actions, of questions that called each tool they need, of the composed questions among them that called every tool they need, of answers spoken whole with every sentence passing the number check, and the median time from the text to the actions or the first sentence. It prints a line for each utterance, with the rounds its exchange took, the tools it called and, for an answer the number check cut, "failed the number check" and the number that failed, as written (`-> fuel_routes, cut at "13%"`), never the sentence; an answer with no sentence spoken shows as "no answer", with how its exchange ended below it, in the log's words, never as a failed check (#274). The rounds and the ending are what `Answers.AskAsync` returns (`ExchangeEnding`), not a search of the log, so that a change of the log's wording can't break the measure; and the summary, which names the thinking setting. The number is the made-up ledger's, printed to the console and kept in no file (DATA-19, #270). A chain the fourth request's `tool_choice` `none` cut shows as "4 rounds, the last with tool_choice none".
- **Thinking, as an option**: `--thinking off`, the default, sends the requests as the app does ("One Exchange"); `--thinking low` sends adaptive thinking at `low` effort (`"thinking": {"type": "adaptive"}` and `"output_config": {"effort": "low"}`, `LlmThinking.AdaptiveLow`), so that the two can be compared on the composed questions (#200). With thinking on, a response can begin with `thinking` blocks, empty but for their signature, which `MessagesClient` reads and the exchange sends back unchanged with the tool results, as the API asks; they hold nothing from the PC, and the log never names them.
- **The result**, on Claude Haiku 5.5 for every request. The thinking-off column is #273's run, after the changes below; the `low` effort column is #266's run, before them, and was not run again:

  | | Thinking off (#273) | Adaptive, `low` effort (#266) |
  |---|---|---|
  | Commands given the right actions | 19 of 23 | 20 of 23 |
  | Questions given the right queries | 35 of 37 | 35 of 37 |
  | Composed questions calling every tool they need | 4 of 6 | 4 of 6 |
  | Answers passing the number check | 32 of 37 | 35 of 37 |
  | Median time to the actions | 740 ms | 951 ms |
  | Median time to the first sentence | 1,544 ms | 1,920 ms |

  Every command took one round, and every question two, but for two that took three and the composed questions, which took two to four. One composed question was cut by the fourth request's `tool_choice` `none`.
- **What changed between #266's run and #273's**: the set's `open_the_doors` line is "pop the doors open" rather than "open her up" (#268); `usual_fuel`'s description points to `nearest` (#269); and each cut answer's line gives the number that failed (#270). #266's run with thinking off had 21 of 23 commands, 33 of 37 queries, 3 of 6 composed questions and 32 of 37 answers passing the check, at 792 ms and 1,599 ms.
- **The setting chosen: thinking off** (#200, #266). In #266's runs, adaptive thinking at `low` effort answered one composed question more of six, and the two runs missed different composed questions but one, which is the model's own sampling rather than a marked gain. #273's run with thinking off reached the same 4 of 6. Thinking costs about a third of a second before every answer is heard. So the app's requests keep thinking off, the exchange and the later rounds stay on Haiku 5.5, and the worst hour is the first row of "The Cost of the Worst Hour".
- **The misses with thinking off** (#273):
  - **Commands**: "pop the doors open" chose `open_the_doors`. "Open her up", in #266's run, chose no action in both settings; that is the safe reading, since it may as well mean the throttle, so `game_action`'s description gets no hint for it, which could open the doors where the player meant something else, and the set measures the doors with a phrasing that can only mean them (#268). "Gear in, then vertical thrusters on" chose `deploy_landing_gear` for "gear in", the opposite of what was meant, as in #158's run; "dump all the decoys now" chose `launch_decoys` rather than `panic_decoys` (#164). "Get me out of here" and "blow the ship up" chose no action, which errs on the safe side for eject and self-destruct (#164).
  - **Queries**: none. "What did I spend on ammunition last month" called `running_costs`, with `costs_by_stop` beside it.
  - **Composed questions**: "will I make it, and if not where's the nearest refuel" called `usual_fuel` and `nearest`, as #269's pointer asks. "How far is the place I earn most from here" called `earnings_by_place`, `distance` and `where_am_i`, never `where_is`, and the fourth request, sent with `tool_choice` `none`, came back with no text, for which the player hears "No answer came." (#274). "When was I last at the nearest refinery" called `nearest` three times and never `last_visit`: the made-up store's only refinery is Everus Harbor, where the player is, so there was no place to pass on (#275). Green Glade Station's refinery in the made-up store gives it one (#277), which the next run measures.
  - **The number check** cut four answers, each on a figure no result held ("Checking the Answer" gives the cause): both `fuel_routes` questions at "half", "where have I been today" at "three", and "what did the Cutlass make after its running costs this month" at "137,150". The player hears what passed and then the "couldn't check" clip. The fifth answer not counted as passing is the empty one above.
- **The misses with thinking at `low` effort** (#266): "pop a flare and drop some chaff" lost the noise, as "chaff" has before (#164), besides "open her up" and "get me out of here". "Where did I pay for fuel on today's route" called `costs_by_stop` without `day_route`, and "will I make it…" called `usual_fuel` alone. The number check cut one `fuel_routes` answer and the ammunition question.

### The Keys

The key is the player's Anthropic API key, which spends their money (DATA-15, DATA-22).

- **Kept by Windows' Credential Manager**, as a generic credential named `Quartermaster/anthropic`, persisted on this PC alone (`CRED_PERSIST_LOCAL_MACHINE`), with the key as its blob in UTF-8, through `CredWriteW`, `CredReadW`, `CredDeleteW` and `CredFree` called with `LibraryImport`, so that no package is needed and it stays AOT-clean. `cmdkey /list:Quartermaster/anthropic` shows it, without its value.
- **Read when a request needs it** (`IKeyStore.Read`), held only while that request is built and sent, and never kept in a field, the settings, the log or an exception's message. A failing call's exception names the call and Windows' error code alone. No managed buffer holds the key's bytes: it is decoded from the credential's own memory, which `CredFree` releases, and written from the stack, fixed for the call and zeroed after (`CryptographicOperations.ZeroMemory`). Every buffer that held its characters is cleared once used.
- **`quartermaster key set anthropic`** reads the key from the console without echoing it, never from an argument, an environment variable or a file (DATA-22): with the input redirected, as from a pipe or a file, it refuses. The key is read into a buffer on the stack, cleared once used, so that it is never on the heap, where a compaction can leave copies that no clearing reaches. Spaces at either end are dropped, as a paste may add them. It checks the key's shape (`sk-ant-`, at least 20 characters, no space), stores it, replacing one set before, and tells the player to set a monthly spending limit in the Anthropic Console (CLOUD-8). It sends nothing, so that setting a key costs nothing and the first use is the test. It exits 0 when the key is kept, 1 when it is not, and 2 for a key of another shape.
- **`quartermaster key remove anthropic`** deletes it, and **`quartermaster key status`** says whether it is set, never any part of it.
- **The tray** names a missing key on voice's line ("Voice on, answers off: no Anthropic key"), as a note, not a problem, since voice works without it ("Offline"). The background app checks only whether the key is there, through the sender (`LlmSender.HasKey`), at each switch-on, as it reads the settings then, so that a key set meanwhile takes effect at the next switch-on; the log says answers are off, and the sender logs a store Windows refuses by its error code.
- **The secret scan finds such a key** (DEV-14): a made-up key of its shape, committed to a throwaway repo outside the working copy, was found by gitleaks' default rule `anthropic-api-key`, so that `.gitleaks.toml` needs no rule of its own.
- **The code** is `IKeyStore` and `ApiKeys` in `Keys/`, `CredentialKeyStore` in `Native/`, and `KeyCommand` in `src/Quartermaster/ConsoleCommands/`.
- **A key the API refuses** (401 or 403) ends the exchange, and the tray says so ("Voice on, answers off: the Anthropic key was refused") until a request is accepted, so that the player sets it again. A debrief's request counts as one: it can set the refused state and clear it, since the questions and the debriefs send through one `LlmSender`, which checks and reads the key, bounds, times and logs each request and keeps the state.

### Offline

Without a key, without a network, or with the API failing, the LLM is not there, and everything else still works (`docs/brief.md` "The LLM's Place"):

- **Still working**: the fixed phrases, the confirmations, carrying out a command, the prerecorded clips, the callouts, the debriefs in their plainer fallback ("Without the LLM"), recording the ledger and the console report.
- **Not working**: a phrasing no fixed phrase matches, a question about the ledger, and a question about a place. The store of places is on the PC, but only the LLM reads the question.
- **What the player hears**, for an utterance the LLM would have had: "No key for answers." without a key, and "No answer came." when a request fails, once for each utterance, since the player asked. Nothing checks the network beforehand: a request that can't connect fails at once.

## What the Player Hears

Quiet by default (`docs/brief.md` "Voice"): a command that was sent gets a short tone, since the game shows the result, and a command that was not sent gets a spoken clip saying why. The clips are prerecorded in the Kokoro voice (ADR 0015), so that they play at once ("The Clips"). The callouts' clips are in "The Callouts", and the app's own phrases' in "The App's Own Phrases".

| When | What plays |
|---|---|
| Every command of an utterance sent | a short acknowledgement tone |
| Not understood, or a confirmation with nothing waiting | "Say again." |
| An utterance for the LLM, with no key | "No key for answers." |
| An utterance for the LLM, its request failed, timed out or refused, its answer held no text, or the exchange failed in any other way | "No answer came." |
| An utterance for the LLM, past 60 exchanges in the hour | "Answers are paused for now." |
| An answer with a number no query gave | "I couldn't check that answer." |
| An action asked for in an exchange that called a query | "Say the command on its own." |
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
- **A clip that is missing** has a Windows system sound stand in for it (`MessageBeep`): the question sound for a destructive command's question, and the exclamation sound for every other clip. The log records which clip it stands in for ("A system sound stood in for the clip no_focus"). The tone needs no file, so it always plays.
- **Every reply goes through the speaker's queue** ("The Rules"), as an answer: `BackgroundApp` turns each `Reply` of `CommandRunner`, a union with a case for each reply above and `Question(FixedPhrase Command)` the only one naming a command, into the tone or its clip, and each `PressDropped` that `PushToTalk` raises into "Too long." or "Can't mute the chat.". The button is still held when either is raised, so the speaker plays it at the release.

## When the App Speaks Unasked

What the app says without being asked: the callouts and the debriefs. Rules in the code decide each one, never the LLM, so that it does not chatter (`docs/brief.md` "Voice"). Silence means nothing needs saying.

### The Rules

- **One voice at a time.** Everything the app says goes through one queue, `Speaker`, on a thread of its own while voice is on, in this order of priority: what answers the player's own utterance (the clips above and an answer), then a callout, then a debrief. A callout waits for the end of an answer, and plays between two sentences of a debrief, which then goes on.
- **Nothing plays while a push-to-talk button is held**, so that the microphone never hears the app. A press stops whatever is playing at once: `PushToTalk` raises `Held` as a button comes to be held and as it is let go, and the speaker stops and waits meanwhile. A clip or an answer cut short is dropped too, since the player pressed to speak again. A callout cut short is not played again, since the player heard its start. A debrief cut short is dropped, and "debrief" asks for it again ("The App's Own Phrases"). So a tap of either button, too short to be a command, silences the app for that moment.
- **A saying that fails is dropped, and the queue goes on**: playback that fails is logged as a warning, and any other exception is logged by its type (DATA-6), as the dispatcher logs one, so that one saying can't end the speaker's thread. A voice that fails to load in any way is missing, as when its files are, so that the voice off never throws on its account.
- **Each callout is checked again just before it plays**, and dropped if its condition no longer holds, as when the ship has refuelled while an answer played. A callout that has waited 30 seconds is dropped, since it speaks of a moment that has passed.
- **At most one callout in 30 seconds**, whichever it is, besides each callout's own limit ("The Callouts"), so that two readings crossing their thresholds together are not heard back to back. The later one waits, within its 30 seconds.
- **Only while the game runs** and the player is in the universe, for a callout. A debrief needs only voice on, so that a session's end is debriefed once the game has gone.
- **The rules are a plain class**, `Callouts` in `Quartermaster.Voice` (`Speaking/`), fed the readings and the ledger's events as cases of its own input union, `CalloutInput(HydrogenMinutes, FlightState, Refilled, CalloutTick, TripFuel)`, taken by an exhaustive switch, with the time, and returning the clips due, at most one at a time. So a test drives each rule with made-up readings and a made-up clock, with no game, ledger or audio. `CalloutFeed` feeds it on the dispatcher, and `BackgroundApp` passes it on while voice is on: the hydrogen through `HydrogenEndurance`, `CurrentTrip`'s seat, ship and landing as a `FlightState` when they change, and the recorder's confirmed refill as `Refilled`; the stream going down is a `FlightState` out of the universe ("Hydrogen at This Burn"). A frame reaches the rules only when the flight changes, and the hydrogen only at a step of 0.01, so in steady flight neither may come for a minute or more. So `CalloutClock`, a job of the scheduler, feeds a `CalloutTick` every second while voice is on and the stream is up, and the 15 seconds' hold and the 30 seconds' gap pass whether or not anything changed. Each clip due goes to the speaker as a callout, with `Callouts.StillDue` as its check before it plays.

### Silencing

- **Voice off** silences everything: nothing of voice is loaded or runs ("Switching Voice On and Off").
- **The tray menu's "Callouts" and "Debriefs" items**, each with a check mark, under "Voice", switch each on and off. They are on when voice is first switched on, and kept in the settings, so that the choice lasts.
- **"Mute callouts"**, spoken, silences both until "callouts on", until the game stops, or until voice is switched on again. It is held in memory only (`Callouts.Muted`), so that a mute forgotten in one session does not silence the next. A callout that falls due while muted counts as played, so that nothing stale plays once the mute ends. The tray's items are the lasting setting, kept as `callouts` and `debriefs` in the settings. `CommandRunner` hands the app's own phrases to `OwnPhrases`, in the executable's `App`, which plays "Callouts muted." or "Callouts on.", and asks `DebriefTriggers` for a debrief.
- **A press** stops what is playing ("The Rules").

### The App's Own Phrases

Commands to the app, not to the game. They are matched as the fixed phrases are ("Matching"), but only as a whole utterance of their own, as the confirmations are, so that they never mix with a game's command. Nothing is sent to the game, and none reaches the LLM.

| Phrase | Variants | What it does |
|---|---|---|
| mute callouts | quiet, be quiet | Silences the callouts and the debriefs until "callouts on" or the session's end. Plays "Callouts muted." |
| callouts on | unmute callouts | Ends the mute. Plays "Callouts on." |
| debrief | debrief me, debrief run | The debrief of the last run closed this session, or of the session so far with none ("The Debriefs") |
| debrief session | session debrief | The debrief of the session so far |

They are kept in a table of their own beside the phrase table, so that a test checks that no phrase or variant of one is also in the other, once normalised.

## The Callouts

Each callout speaks a derived reading (`docs/brief.md` "Derived Readings") at a moment it matters, and passes the test for a feature: it says what the game does not show. The game shows the hydrogen as a share of the tank, but not how long it lasts at this burn, nor what the next trip usually takes.

### Hydrogen at This Burn

| | |
|---|---|
| **The reading** | The minutes of hydrogen left at the current burn: the hydrogen now over its fall per minute |
| **Computed** | `HydrogenEndurance`, in `src/Quartermaster.Core/GameState/`, from the game-state layer's `hydrogen_fuel` (`docs/telemetry.md` "Readings"), fed by `CalloutFeed`, so that the overlay and the Stream Deck take the same reading later |
| **Triggers** | The minutes left fall below 10, then 5, then 2, and stay below for 15 seconds |
| **Plays** | "Hydrogen for ten minutes at this burn.", and the same for five and two |
| **Repeats** | Each threshold once, until the minutes left rise above one and a half times it, or the tank is refilled, or the player lands |
| **Only while** | Seated as `PILOT`, not landed, with a reading |

- **The fall** is measured over the last 3 minutes of flight, from the times the reading crossed its steps. The reading moves in steps of 0.01 of the tank, so the fall is the drop between the first and the last step crossed in the window, over the time between them. With fewer than two steps crossed, or less than 60 seconds between them, there is no reading, since the burn is too slow to measure or the flight has just begun. A slow burn then says nothing, which is right: its fuel lasts.
- **It starts again** at a landing or a take-off, a refill, a change of ship, the stream going down, or leaving the seat, so that a rate from another moment is never used. The take-off keeps a refuel's rise out of the flight's window even when the refill was too small or too short to count.
- **The ship, the seat and the landing have one owner**, `CurrentTrip` (`src/Quartermaster.Ledger/`), with `Seats.IsPilotSeated` as the one rule for sitting as the pilot, which the ledger's context reads too. The landing is the frame's flag as it is, not held for 2 s as the ledger's is, so that the callouts see it at once. So `hydrogen_at_this_burn`, `usual_fuel` and the trip's callout read one ship, and forget it at the same moment: when the stream ends, the game stops, or the player joins or leaves a server.
- **A refill is the recorder's**: a rise of 0.02 or more in all while landed and powered, settled for 5 s (`RefillWatch`, `docs/ledger.md` "The Ship's Fuel"). The recorder raises `Refilled` for each it confirms, of either fuel and in or out of a session, so that a refuel that climbs one step at a time counts for the callouts as it does in the ledger. `HydrogenEndurance` keeps no refill rule of its own. A rise in flight, as a scoop's, is no refill.
- **The code**: `CalloutFeed`, in the executable's `App`, takes every input of the recorder's after the recorder, hands it to `CurrentTrip`, and passes the callouts a `FlightState` when the ship, the seat, the landing or the stream changes, a `HydrogenMinutes` at each, and a `Refilled` at each confirmed refill. When voice is switched on it hands them the flight as it is, since they were fed nothing while it was off. The reading's tool asks it for the hydrogen now on the dispatcher. Its tests drive it without the app.
- **The 15 seconds** keep a burst of boost from calling, since a few seconds at full burn would cross a threshold and come straight back.
- **The thresholds are fixed**, so that the number is part of the clip ("The Clips").

### Fuel for the Trip


| | |
|---|---|
| **The reading** | The fuel the next leg usually takes in this ship, against what is in the tank |
| **Computed** | `LedgerLegs.Usual` (`docs/ledger.md` "The Fuel a Leg Usually Takes"), run by the executable with the ship, the stop, the target's destination and the fuel now from `CurrentTrip`, as the `usual_fuel` tool is ("The Ledger's Queries as Tools") |
| **Triggers** | A quantum target is set while at a named stop, and the route has three legs or more in this ship |
| **Plays** | "Not enough hydrogen for this trip." when the tank would run dry on a usual leg (what is left after the median is below 0). "Hydrogen is tight for this trip." when only the leg that used the most would run it dry. Nothing when both leave fuel. On 5.0, the same for the quantum fuel |
| **Repeats** | Once for each destination targeted, and again only for a target set after a refill or 10 minutes later |
| **Only while** | Seated as `PILOT`, at a stop |

- **Quiet when the fuel is enough**, so that it speaks only to warn. "Will I make it" asks the figures of the LLM through `usual_fuel`, and a debrief can name them.
- **The kinds without a reading now**, as the quantum fuel on 4.10, give no callout.
- **The code**: the executable's `BackgroundApp` hands each `Game.log` line of a target set with a named destination, after `CurrentTrip` has followed it, to `TripFuelCheck`; while voice is on and the player sits as the pilot at a named stop, it loads the ledger's records off the dispatcher, works out `TripFuelCheck.Kinds` (each kind with a median and a reading now, and what would be left after the median and after the most), and posts them to the dispatcher as `TripFuel`, a case of the callouts' input. `Callouts` picks the clips: `hydrogen_not_enough` or `hydrogen_tight`, and `quantum_not_enough` or `quantum_tight`, each kind after the 30-second gap. It keeps the time of each destination's last callout, forgotten at a refill of either fuel as the recorder confirms it ("Hydrogen at This Burn"), which also drops a trip's callout waiting. One due while silenced counts as played.

### What Is Not a Callout

- **Seconds of boost left**, a derived reading for the overlay: the boost bar is on the HUD where the player's eyes are, and in the few seconds a boost lasts a spoken callout would come too late. It fails the test as a callout.
- **The hydrogen or quantum fuel as a share**, the countermeasures, the shields and the hull: the HUD shows each.
- **A run's result**: the debrief at a run's end says it ("The Debriefs").
- **A callout is added** only with its table here, its reason against the test, and its reading's place in the code.

## The Clips

Every fixed thing the app says is a prerecorded clip, so that it plays at once (ADR 0015).

- **The list is in the code**, `ClipTable` in `Quartermaster.Voice`: for each clip its name (`hydrogen_ten_minutes`) and its words. It holds every clip of "What the Player Hears", the callouts and the app's own phrases. The code names a clip only by `ClipTable`'s constants, and a destructive command's question by `ClipTable.Question`, which alone knows the `confirm_` prefix and, through `IsQuestion`, tells a question from a warning for the system sound standing in. A test checks that each clip played has a row, and that no clip's name is a string literal outside the table.
- **`quartermaster voice clips`**, a console command, makes them with the Kokoro voice of ADR 0015, as 24 kHz mono 16-bit WAV files in `clips\` in the app's folder (`docs/app.md` "Where Its Files Live"), one a clip, named by the clip's name. It writes `clips\clips.txt` beside them: a line a clip, of its name, the SHA-256 of its words, the voice's name and the model's SHA-256, separated by tabs. So a clip whose words or voice changed is made again, and the rest are kept. It needs the speaking voice ("The Speaking Voice"), and exits 0 when the clips are made, and 1 when the voice can't be loaded or a file can't be written.
- **`quartermaster voice test-speech`** plays "Say again." and then speaks a made-up answer with figures, a ship and the game's place names, through the same queue as the background app, so that the player hears both without the game or a key. It names what is missing, and exits 0 when both played and 1 when either could not.
- **They stay out of the repo**, since any copy of the app can make them again from the voice's model, which `setup` fetches. `setup` offers to make them once every model file is in place.
- **Checked at switch-on**: a clip missing, or whose line in `clips.txt` doesn't match the table, is a note on voice's tray line ("Voice on, clips missing"), and a Windows system sound stands in for it, so that a refusal is still heard. Voice still works. The log names the clips missing.
- **The acknowledgement tone** is not a clip of the voice: the code makes it (`Tone`), 120 ms of a sine at 880 Hz, faded in and out over 10 ms, so that it needs no file. It is made once, at the clips' rate (`Tone.AtClipRate`).
- **A clip's file is read into a rented buffer** and turned into its samples from there, so that a clip over 85 KB puts no array of its bytes on the large object heap; a clip's line in `clips.txt` hashes its words on the stack. The speech model's and the voice's files are checked against their pins with the hash written and compared on the stack (`SpeechFiles.Matches`).
- **A number in a clip is part of its words.** Each callout's number is one of a fixed few, its thresholds, so that each is a clip of its own ("Hydrogen for five minutes at this burn."). No clip is joined from clips of single numbers, since words recorded apart and joined sound broken. A figure that varies is spoken through text-to-speech, in a debrief or an answer, where its words are written out by the code (ADR 0015).
- **Played** through WASAPI in shared mode, on Windows' default playback device (`eConsole`), with Windows converting from mono 16-bit at the clip's rate, and the same source-generated COM interop as the capture ("The Audio"). Each thing said opens a client on a thread of its own, fed every 10 ms, and releases it once played, so that nothing is held open between two.
- **What waits to play is a ring of 400 ms** of 16-bit samples per stream (`SampleRing`), twice the client's buffer: a write converts into it and waits while it is full, and the feed copies straight into the client's buffer, so that a clip or a debrief of any length allocates nothing as it plays and puts nothing on the large object heap. A write waiting is cancelled with the rest when a press stops what plays. The ring is zeroed at the stream's end, so that nothing of an answer stays in memory (DATA-19). A clip is loaded from its file when it is first played, and kept in memory while voice is on: about 50 clips of 2 seconds at 24 kHz is under 5 MB.

## The Speaking Voice

Dynamic text, an answer or a debrief, is spoken on the PC by Kokoro v1.0 with the `bf_isabella` voice, through sherpa-onnx's C API (ADR 0015).

- **The DLLs ship beside the executable**: `scripts/publish.ps1` downloads sherpa-onnx 2.0.3's `win-x64-shared-MT-Release` archive, checks its SHA-256, and copies `sherpa-onnx-c-api.dll` and `onnxruntime.dll` into the output, and none of the release's other files.
- **Kokoro's files are in `kokoro\`** in the app's folder, as `%LOCALAPPDATA%\Quartermaster\kokoro\`: `model.onnx`, `voices.bin`, `tokens.txt` and `lexicon-gb-en.txt`, from sherpa-onnx's `kokoro-multi-lang-v1_0` package, about 360 MB. They are not published with the app.
- **`quartermaster setup` fetches them** on the player's consent (ADR 0016), or the player places them by hand. It takes them from sherpa-onnx's own `tts-models` release: the archive `kokoro-multi-lang-v1_0.tar.bz2`, 334 MB, pinned by its SHA-256 (`SynthesisFiles.ArchiveDownload`), unpacked with Windows' own `tar.exe`, of which only the four files are kept, each checked against its own pin ("Setting Voice Up"). The official archive is used, not a mirror's single files, so that the files come from where ADR 0015 took them and no second source has to be trusted; it costs a larger download once, and needs no package to read bzip2 (#160).
- **Every file is pinned** (DEV-13): each DLL and each of Kokoro's files is named with its SHA-256 in `SynthesisFiles`, and checked before the first is loaded. Switching voice on only checks that they are there, so that it stays quick; one missing is the note "no speaking voice" on voice's tray line, and a load that fails sets it too. Then no dynamic text is spoken, and the clips go on playing.
- **The game's lexicon**, `game-lexicon.txt`, is in the repo in `src/Quartermaster.Voice/Speaking/` and ships beside the executable. It holds each place, ship, faction and term of the game that Kokoro's lexicon lacks, a line a word: the word in lower case, then Kokoro's symbols, each set apart by a space. Both lexicons are passed to the voice, separated by a comma. A test holds the words the app is known to say that Kokoro lacks, so that each is in the file. A word found spelled out is added to the file and to that test together.
- **Loaded while voice is on** (ADR 0017): `Speaker.Start` loads it on a worker thread as voice is switched on, and `Speaker.Stop` frees it as voice is switched off. Text that comes while it loads waits for it, and a voice that failed to load is tried again at the next text. Nothing frees it in between, since freeing it gives back none of its memory and each load adds more ("With Voice" in `docs/app.md`).
- **Its settings**, as ADR 0015 decides: four threads (fewer on a PC with fewer cores) on the CPU, debug output off, speaker 22, one sentence at a time, and a silence scale of 0.2.
- **The text is made ready in code** before it reaches the voice (`SpokenText.ForVoice`): the characters GAME-13 names taken out, a date or month as the tools give it written in words in British order with its year (`2026-11-28` is "the twenty eighth of November two thousand and twenty six", `2026-11` "November two thousand and twenty six"; one that is no real date, such as `2026-02-30`, is left to be read as figures), every figure written in words (`NumberWords`: "12,400" is "twelve thousand four hundred", "0.6" "zero point six", "3rd" "third", "12%" "twelve percent", in British English with "and" after the hundreds), an ampersand as "and", and every other sign but `. , ! ? ; :` made a space. Then each word is looked up in the two lexicons (`Lexicon.Prepare`): one in neither is spelled out a letter a word, and a letter in neither is left out. So the voice is never handed a word it would skip, and its standard error never names one (R14). A sentence with no word is not handed to it.
- **Spoken as it is made**: the text is split into sentences, and each sentence's samples are written to the playback as the voice hands them back, so that the first is heard while the next is made.
- **The interop** is `SherpaMethods`, the header's structs field for field, with a test of their sizes and offsets, and `SherpaSynthesis`, whose callback hands each piece of a sentence on as a span over the library's own buffer (`SampleSink`), copying nothing, and keeps any exception from crossing the library's frames. The playback's ring takes the span ("The Clips"). The DLLs are loaded by their full paths and bound with `NativeLibraries`, which serves `whisper.cpp`'s too.

## Setting Voice Up

`quartermaster setup` fetches the model files voice needs and the app does not ship, on the player's consent, so that another player can set voice up without placing files by hand (ADR 0016, CLOUD-12). The tray's "Set up voice" opens it in a terminal.

- **What it fetches**: the speech model, `ggml-base.en.bin` ("The Speech Model"), and Kokoro's archive, of which only the four files of "The Speaking Voice" are kept. Each download's address is a constant beside its pin (`SpeechFiles.ModelDownload`, `SynthesisFiles.ArchiveDownload`), so that moving a pin moves its address too. A file is fetched only when it is missing or fails its check; Kokoro's archive when any of its four does. The DLLs are not fetched: they ship beside the executable.
- **Show, then ask**: it lists each download with its size and host, and the total, and asks once, `[y/N]`, where Enter is no. With redirected input it refuses, as `key set` does, so that no script answers for the player.
- **Fetched safely**: over HTTPS from the address named, with Windows' certificate checks on and redirects followed, since both hosts serve their files through another host and the pin, not the host, vouches for the file. Each is written to a temporary file in the app's folder, never past its pinned size, hashed as it is written, and moved into place only on a match. One that fails, and one cut short, is deleted. The progress shows in the console as a share.
- **Kokoro's archive** is unpacked by Windows' own `tar.exe`, by its full path in the system folder, into a temporary folder in the app's folder, with only the four members named; each is checked against its pin and moved into `kokoro\`, and the archive and the folder are deleted. On a PC without `tar.exe`, setup says so, fetches only the speech model, and points to placing Kokoro's files by hand.
- **It ends with a check**: each model file in place or not. With all in place it offers to make the clips (`voice clips`) and play the test speech (`voice test-speech`), each `[y/N]`, and names the steps that remain: picking a button, the mute key, the Anthropic key, and switching voice on.
- **Run again**, it fetches nothing that is in place and passes its check, so it is safe after an update that moves a pin.
- **Nothing of it reaches the app's log**: it is a console command, and logs to the console only, as the others do ("The App's Log" in `docs/app.md`).
- **Placing the files by hand stays possible**: the speech model in the app's folder, and Kokoro's four files in `kokoro\`, as "The Speech Model" and "The Speaking Voice" say.
- **On the real hosts**, a run on an empty folder fetched both downloads in about 30 seconds and kept all five files, and a second run fetched nothing.

## The Debriefs

A debrief tells the player, in a few sentences, what a run or a session earned and how it compares, from figures the code worked out (`CLAUDE.md` "Ground Rules"). The LLM words it, Claude Sonnet 5.5 ("The Models"), and the code checks every number before it is spoken.

### When One Is Given

| Debrief | When | Length |
|---|---|---|
| A run's | A run closes ("How a Run Is Made" in `docs/ledger.md`), once 2 minutes have passed with no other entry of its run | At most two sentences, about 10 seconds |
| A session's | The session ends as `left` or `quit`, and closed at least one run | At most four sentences, about 30 seconds |
| On request | "debrief" or "debrief session" ("The App's Own Phrases") | As the debrief asked for |

- **The 2 minutes** let a trade sold at several terminals, or a reward and the entries just after it, be one debrief and not several. An entry of the run within them starts the 2 minutes again.
- **A run is debriefed once.** An earning that joins a run after its debrief ("An earning that comes later") gives none, so that a run is not told twice.
- **A session that ends as `game_stopped`**, as after a crash, gets none, since the player is most likely starting the game again. "Debrief session" in the next session covers only that one.
- **A run's debrief due while another debrief plays** waits for it to end.
- **The executable notices a run's close** from the records: each credit, a rise of the layer's `balance` reading (`DebriefTriggers.Balance`), starts a timer of 2 minutes again, and when it fires `DebriefTriggers.RunClosedAsync` loads the records, works out the report, and gives a debrief for the newest run closed in the last session after the last one debriefed. The runs debriefed are kept in memory, so that a run is debriefed once while the app runs.
- **A session's end** is the `Game.log` line of the player leaving or quitting, the recorder's input `ServerLeft` or `GameQuit`, which ends a session as one of `DebriefTriggers.DebriefedEnds` (`left`, `quit`); 10 seconds later, once the recorder has written it, `DebriefTriggers.SessionEndedAsync` gives the debrief of the last session when it ended so and closed a run, once.
- **Unasked, a debrief needs** voice on, the tray's "Debriefs" on and no "mute callouts", both when its wait starts and when it ends (`DebriefWaits`), so that one silenced during the 2 minutes or the 10 seconds is not looked for, and no request reaches the LLM. Switching voice off ends both waits. One asked for with "debrief" or "debrief session" is given whenever voice is on, since the player asked.

### What It Covers

The code builds the debrief's figures from the ledger's methods, as the queries of "The Ledger's Queries as Tools" are built, with the same rounding and bounds. They are not tools the LLM can call: the code runs them before the request.

| Debrief | Figures |
|---|---|
| A run's | The run's activity, ship and faction, its profit, its hours, its rate and the running costs counted against it, as `recent_runs` gives a run. Then how it compares: its place by rate among the last ten closed runs of its activity, itself included ("3rd of 10"), and their median rate, worked out by the code. With fewer than four such runs, no comparison |
| A session's | The session's length in the universe, in hours; its closed runs, as `recent_runs` gives them, up to five, the most profitable first, with the count of the rest; their total profit; that profit over the session's length, as the session's rate; its running costs paid; the legs it flew; and from `ledger_status` the runs still open and the entries waiting for a label |

- **The session's rate** is the profit of the runs closed in it over its hours in the universe, so that time between runs counts. It is the derived reading "this session's aUEC per hour" (`docs/brief.md` "Derived Readings"), worked out in `LedgerDebriefs.Session`, beside the report's `LedgerMeasures`, with a run's comparison in `LedgerDebriefs.Compare`. A run is compared with the closed runs of its activity whose work ended no later than its own, so that the comparison is the one at its close.
- **The comparison is worked out by the code**, its place and the median, so that "your third best of the last ten" is a figure the app computed.

### How It Is Worded

- **One request**, with a system prompt of its own, today's date and the debrief's figures, and no tools, so that nothing a debrief returns can act in the game (GAME-16). It counts as an exchange against the hourly bound (CLOUD-7), and keeps the other limits of "The Limits", with `max_tokens` of 200 for a run's debrief and 400 for a session's.
- **The system prompt** asks for the length of the table above, the figures copied as given, plain spoken English, no lists, and nothing that is not in the figures.
- **Checked whole before any of it is spoken**, since no one waits on it: every number must be one of the figures sent, as for an answer ("Checking the Answer"), and the sentences must be no more than the debrief's length. A debrief that fails either is replaced by the fallback below, so that a debrief is never cut part-way.
- **Spoken through text-to-speech** (#141), as an answer is (ADR 0015), as a debrief in the speaker's queue.
- **The code** is `Debriefs` in `Quartermaster.Voice` (`Llm/`), with the figures as the allow-list's records `RunDebriefFigures` and `SessionDebriefFigures`, and its fallback templates; and, in the executable's `App`, `DebriefTriggers`, which takes the credits, the session's end and the phrases, decides when one is due, gives it off the dispatcher and builds its figures, and its `DebriefWaits`, which holds the 2 minutes and the 10 seconds. The questions and the debriefs share one hourly bound (`ExchangeBudget`) and one sender (`LlmSender`), so that a debrief's request is logged as a question's, with its time, and a key refused or accepted during a debrief shows on the tray.

### Without the LLM

With no key, no network, the API failing, the hourly bound reached, a debrief that fails its check, or its wording failing in any other way, the debrief is the fallback: a template in the code for each debrief, filled with the same figures and spoken through text-to-speech. So a debrief works offline, in plainer words.

- **A run's**, made up: "Contract run done. Profit 12,400 aUEC in 0.6 hours, 20,700 an hour, 3rd of your last 10."
- **A session's**, made up: "Session over: 2.5 hours, 4 runs, profit 51,000 aUEC, 20,400 an hour. 1 run still open."
- **A part with no figure is left out**, as the comparison with fewer than four runs.

## Text From the Game Spoken

A faction, a stop's name and a ship's class come from the game, in an answer, a debrief and its fallback (`docs/security/the-game.md` "Text From the Game").

- **Cleaned before it is spoken**: the characters GAME-13 replaces are taken out (`UnsafeCharacters` in `Quartermaster.Core`, whose ranges the report's `ConsoleText.Clean` replaces), and a value longer than 64 characters (`GameText.LongestName`) is cut there (`SpokenText.Name`, CLOUD-11). A name in a tool's result is a `GameName`, which only `SpokenText.Name` and `SpokenText.ShipName` make, so that it reaches the answer cleaned ("The Allow-List").
- **A ship's class is spoken as a name** (`SpokenText.ShipName`): its underscores made spaces, and a leading maker's code of four capitals dropped, so that `DRAK_Cutlass_Black` is "Cutlass Black". Where the class has no such code, it is spoken as it is, cleaned.
- **A word in neither lexicon is spelled out** and counted in the log without its text (ADR 0015), so that a name is never dropped silently.
- **A number in a name** is spoken as part of the name, and is not checked as a figure: the check of an answer's or a debrief's numbers first takes out each name the exchange sent, so that a stop named with a digit doesn't fail it ("Checking the Answer").
- **Only 0 to 9 are digits**, where a figure or a date is read, to be spoken in words or checked: `NumberWords`, `SpokenText`'s dates and `NumberCheck`. A fullwidth or Arabic-Indic digit in a name is read as no figure, so that it can't throw. It is not spoken either, since only letters and a few signs reach the voice.
- **Spoken as plain text** (CLOUD-11), with nothing that could change how it is spoken.
- **Made ready with few copies**: `SpokenText.ForVoice` keeps the words and signs, joins a sign to its word and makes runs of spaces one in a single pass into one buffer; `NumberWords` writes each figure from the span of its match into one builder; `Lexicon` looks each word up lowered on the stack, through the set's alternate lookup, and builds a text anew only when a word is spelled out; and `Sentence.Split` makes each sentence a string once, trimmed.

## The App's States

Voice is independent of recording, so it is shown beside the app's state (`docs/app.md` "Its States"), not as a case of it.

- **`VoiceStatus`**, in `Quartermaster.Voice`, a union of `VoiceOff`, `VoiceOn` and each problem as a case of its own, so that a new reason is a compile error until it has a text, as `AppStatus` is. A speech model that can't be loaded throws `SpeechLoadException` with the union `SpeechProblem` of the four speech cases, so that `Recogniser` hands on the status itself and no reason is mapped through a default. `PushToTalk` works it out at each change; `VoiceStatus.Line` adds the notes below to its text, and `BackgroundApp` puts that line in the tooltip.
- **The reasons**: no button picked, and the speech-to-text's DLLs missing, the model missing, a file failing its check, or the library or model failing to load ("The Speech Model"), each of which leaves voice off; a picked button's device missing, which shows until it is back; the microphone denied or unavailable, and the mute key refused or bound in the game, each shown from the press that met it until a press goes through.
- **The LLM's state is a note on that line, not a reason**: no key, or a key refused ("The Keys"), since voice works without the LLM. So are clips missing ("The Clips"), since a system sound stands in for them, and no speaking voice ("The Speaking Voice"), since the clips still play. The notes follow "Voice on", each after a comma: "Voice on, answers off: no Anthropic key, clips missing".
- **The tooltip and the menu's status line** add a second line: "Voice on", "Voice off", or the problem, named, such as "Voice: microphone access is off in Windows' settings".
- **A problem** shows once as a notification, as the app's problems do, with no value in it. A problem that comes from the player's own choice, voice off, shows none.
- **The menu** gains, after "Label entries", "Voice", with its check mark; under it "Callouts" and "Debriefs", each with its check mark ("Silencing", with #144 and #145); "Pick push-to-talk buttons", which opens `quartermaster voice pick private` in a terminal, and the command then offers the shared one; and "Set up voice", which opens `quartermaster setup` in one ("Setting Voice Up").

## The App's Log

What happened, never what was said or answered (DATA-5, DATA-19):

- **Voice** switched on or off, the model loaded and the time it took, a check failed and which file by its pinned name.
- **A press**: its mode, and whether the mute key was sent; a private press that opened no microphone, and why; a press ignored while the last clip is recognised; a button's device missing or back. Never which key or button, or a device's name or IDs (DATA-21).
- **A clip**: its length in milliseconds and the time from the press to its first sample, dropped as too short or too long, or the microphone failing by its error code.
- **Recognition**: the time from the release to the text, and from the release to the commands, so that they can be set beside `voice measure`'s (`docs/app.md` "With Voice"); the count of parts; each command matched, by the phrase table's name for it (`deploy_landing_gear`); or that the text matched nothing and was handed on.
- **Carrying out**: each command sent, or not sent and why; a confirmation asked, given, cancelled, timed out or dropped as voice switched off; the limit of three reached; an exchange in flight ended, the actions it chose dropped, or an utterance dropped as recognised in a session that ended.
- **The LLM**: an exchange started, or refused by the hourly bound or for want of a key; for each request, its model, its time, its token counts from the response's `usage` (the input read anew, the input read from the cache and written to it, and the output: counts only, so that the cache's hits show beside the time), and its HTTP status or the kind of failure; each tool called, by its name only, and each action refused and why; how the exchange ended (actions sent, answered, an answer cut by the number check, timed out, failed, the player moved on), or that none was started since the player had moved on.
- **What the player hears**: each clip played, by its name, and the tone; text spoken, by its kind and its count of sentences; what a press stopped.
- **Speaking unasked**: each callout played, by its clip's name, or dropped and why (waited too long, its condition gone, a press); each debrief given, by its kind, whether it was the LLM's or the fallback and why, or not looked for since debriefs were silenced while it waited; the mute and its end; the callouts and the debriefs switched on or off from the tray, and whether each is on at the start; a clip missing, by its name; and the count of words spelled out.
- **These lines are what `scripts/check-acceptance.ps1` looks for** in Phase 2's in-game checks (`docs/acceptance.md`), so a line changed here is changed in its patterns too.
- **Never** the text, a part of it, a token, the prompt, a tool's parameters or result, the answer, a debrief's figures or words, a reading's value, or the audio. The test of DATA-20 feeds made-up utterances with marker words through matching and carrying out, and fails if a marker reaches the log.

## Where the Code Lives

- **`Quartermaster.Voice`**, a new project in `src/Quartermaster.Voice/` that references only `Quartermaster.Core`, holds push-to-talk, the capture, the speech-to-text's interop, the phrase table and the matching, so that voice's native interop stays out of the ledger and the game's sources (ADR 0011, `docs/app.md` "The Projects"):
  - **`PushToTalk`** switches voice on and off and runs each press: the mute key, the microphone, the 15-second limit, the buffer (`Audio/ClipBuffer`) and the hand-over to the recogniser, with the devices behind `IButtonReader`, `IMicrophone` and `IChatMute`, and the recogniser behind `IClipRecogniser`.
  - **`Buttons/`**: the buttons as the settings keep them (`PushToTalkButton`), and `ButtonMatcher`, which turns what Raw Input reports into the picked buttons' presses and drops the rest.
  - **`Phrases/`**: the phrase table, the whole phrases and the prompt (`PhraseTable`), and `PhraseMatcher`.
  - **`Commands/`**: `CommandRunner`, `GameCommands` and `Reply` ("Carrying Out a Command").
  - **`Keys/`**: the API keys behind `IKeyStore` ("The Keys").
  - **`Recognition/`**: `Recogniser`, the pinned files (`SpeechFiles`), and the speech-to-text behind `ISpeechToText` and `ISpeechLoader`.
  - **`Native/`**: `RawInputButtons`, which reads the buttons and waits for the pick on `RawInputWindow`'s thread, `RawInputData`, which reads `WM_INPUT` and the controllers present, `WasapiMicrophone`, `WhisperLoader` with `WhisperMethods`, `whisper.cpp`'s C API, and `CredentialKeyStore`.
- **The mute key is sent by `ChatMute`** in `Quartermaster.Core`, beside the input queue whose scan codes and bindings it uses, and joined to `IChatMute` in `App` (`SettingsChatMute`), which returns Core's `ChatMuteOutcome` as it is, so that voice sees each outcome Core has, and a new one is never mapped to a refusal unseen. The console commands are `VoiceCommand` in `src/Quartermaster/ConsoleCommands/`.
- **The LLM's part is in `Quartermaster.Voice` too**, in `Llm/`: `MessagesClient`, the client of ADR 0012 behind `ILlmClient`, which writes each request by hand with `Utf8JsonWriter`, each block of the union `LlmBlock` by an exhaustive switch, and reads the stream's events line by line; `Answers`, the loop of an exchange and its limits, which returns how the exchange ended (`ExchangeEnding`, the log's line and the measure's ending), with `ExchangeBudget` for the hourly bound; `SpokenAnswer`, the answer as it streams in, split into sentences and checked before each is spoken; `LlmSender`, which sends each request of an exchange or a debrief: it reads the key, bounds the request by 15 seconds, logs its time and token counts and keeps whether the key was refused ("The Keys"), as one property; `LlmAllowList`, the allow-list's records and their source-generated context `LlmJson`, with the caps and `LlmAllowList.Bounded`, the one helper that writes a tool's result within them, each record saying through `IToolResult` how its rows are capped and cut; `LlmTools`, the tools' schemas and the check of a call's input, which gives the union `ToolCall(QueryCall, GameActionCall, RefusedCall)`, its queries a union of their own with a case for each tool, so that a tool added to the tools is a compile error until it has a case and a query, and a name no query has is refused rather than run as another (a test checks that each tool parses to its own case); `NumberCheck`, the check of an answer's numbers; `Figures`, the rounding; `LlmModels`, the models, in a file of its own; `ILedgerQueries`, which the executable's `LedgerQueries` fills from `LedgerMeasures`; `IPlaceQueries`, which its `PlaceQueries` fills from the store of places; and `IGameReadings`, which its `ReadingQueries` fills from the callouts' readings on the dispatcher. None of it needs the ledger, the store or the game-state layer.
- **What the app says is in `Quartermaster.Voice` too**, in `Speaking/`: `Speaker` and its queue with the union `Saying(ClipSaying, ToneSaying, TextSaying)`, which it plays and logs by exhaustive switches, `ClipTable` and `Tone`, `ClipFiles`, `SpokenText` and `NumberWords`, `Lexicon` and the game's lexicon, the voice behind `ISpeechSynthesis` and `ISynthesisLoader` with its pins in `SynthesisFiles`, and the playback behind `IAudioOutput`; in `Native/`, `SherpaMethods` and `SherpaSynthesis` for the voice and `WasapiSpeakers` for the playback. The rules of `Callouts`, and the debriefs' prompts and fallback templates, join them. `HydrogenEndurance` is in `Quartermaster.Core`, beside the game-state layer it reads, so that every front end takes the same reading.
- **The executable joins it** to the input queue, the ledger and the tray, in `App`, as it joins the other layers: a matched command, or an action the LLM chose that passed its checks, goes to the dispatcher, which queues its press, and the ledger's queries are run there, from `LedgerMeasures` and `LedgerLegs`, into the allow-list's records. So are the ledger's figures for the callouts and the debriefs, which reach `Callouts` as cases of its own input, so that `Quartermaster.Voice` needs no reference to the ledger.
- **The tests** stand the devices, the microphone, the speech-to-text, the LLM, the Credential Manager and the input queue behind interfaces, so that no test needs a device, a model, a key, the network or the game. The LLM's tests answer with made-up responses (ADR 0012).
