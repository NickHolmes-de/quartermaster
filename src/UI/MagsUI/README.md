# MagsUI

The UI executable, `MagsUI.exe`: a NativeAOT program of its own, on Avalonia 12 with compiled bindings only, that holds the app's windows and is a facade over the background app, which it reaches over the pipe (ADR 0043). Only the background app starts it, from the tray's "Settings…" and "Overlay", and by itself at the first start. So far it shows the settings window, which shows a banner while it can't reach the background app, has its pages in ADR 0050's order with the overview, Status, the first start's walk and the opening page the setup's state chooses, and switches the callouts, the debriefs and Start with Windows, switches telemetry on and sets the playback device, the game's folder and the overlay's hotkey through it, and the overlay's placeholder, which shows one reading over the game. How it runs is `docs/app.md` "The UI Executable".

## Entry Points

- `Program`: the single instance (`UiInstance`, its mutex named by `Contract.UiMutexName`), the command line (`UiStart`: `--overlay`, `--page`, `--no-activate`), then Avalonia's Windows platform, Skia and HarfBuzz.
- `App`: opens the window unless started for the overlay alone, runs the link to the background app, shows or hides the overlay as the app says (`OverlayFollower`), and ends the process once neither is shown.
- `MainWindow`, with `SettingsModel`: the settings window, its list of pages, the walk's "Next" and "Skip", and the page shown, each page a model in `Pages/` matched to its view by type.
- `OverlayWindow`, with `OverlayModel`: the overlay, with GAME-14's window styles set on its handle.
- `Link/BackgroundLink`: the handshake through a `PipeClient` of `Mags.Protocol`'s, on the pipe `Contract.PipeName` (`ForTheBackgroundApp`), reading and sending through the `UiEnd` it opens, holding the connection, and trying again while no app answers, with its states in `Link/LinkState`.

## Folders

- `Link/`: the link to the background app and its states.
- `Pages/`: the settings window's pages, each a model and its view: `SettingUpModel` (the overview and its steps), `StatusPageModel` (the link, the game, telemetry, what the build offers, voice, the ledger and the steps left, from the app's typed states), `GameTelemetryModel` (telemetry's state, its "Switch on", what it added and the restart's words), `AudioModel` (the microphone and the playback device, each a `DevicePicker`, the clips, the test speech, and the Callouts and Debriefs switches), `AnthropicKeyModel` (the key kept or removed in Credential Manager, never read back), `GameDataModel` (the store of places' build against the game's, and its update), `KeyBindingsModel` (every key, in three sections, each a `SectionModel` with its view: `PushToTalkModel`, the two modes' buttons; `VoiceChatModel`, the chat's mute key; and `OverlayHotkeyModel`, the overlay's hotkey, picked by a press in the section's own field, whose view gives it the focus and hands it its own key events; the page's view scrolls to a section asked for), `PhrasesModel` (the fixed phrases whose action has no key, asked for as the page opens), `GeneralModel`, whose view opens the folder dialog, and `AboutModel` (the version, the links by name, `AboutLink`, whose addresses alone `AboutLinks` holds and opens, the thank-you list, and the notices read from beside the executable, `NoticesFile`).
- `Native/`: the Windows calls beside Avalonia's, through `LibraryImport`.
- `Themes/`: `MagsDark.axaml`, the UI's look, Mags Dark: its named colours and brushes, Fluent's dark palette and the style classes a view uses in place of a colour of its own, which `App.axaml` includes (`docs/app.md` "The UI Executable").

## Dependencies

- **References**: `Mags.Protocol` and `Mags.Keys` alone of the app's projects, for the pipe's protocol and the API keys' store, and Avalonia's packages (`Avalonia`, `Avalonia.Win32`, `Avalonia.Skia`, `Avalonia.HarfBuzz`, `Avalonia.Themes.Fluent`).
- **Must not reference** a project under `src/Backend/`: what it shows comes over the pipe. `scripts/check.ps1` fails on a reference from `src/UI/` to anything but `src/Shared/` (`docs/app-wiring.md` "The Projects").
- **Must not be referenced** by any project but the tests: it is an executable.

## Tests

`tests/Mags.Tests/MagsUI/`: `Link/` for the link's states, `SettingsModelTests` for the pages, the walk, the overview's steps and the opening page, `StatusPageModelTests` for Status's words for each state, `GameTelemetryModelTests` for Game Telemetry's words, its "Switch on" and its end, `UiStartTests` for the command line, `StatusModelTests` for the link's banner, the settings as the app sent them and the General page's requests, `AudioModelTests` for the clips, the test speech, both devices' lists and the Debriefs switch, `AboutModelTests` for the version, the links' fixed addresses, the notices shown and a section of them for each work thanked, `AnthropicKeyModelTests` for the key's keep and remove against a made-up store, `GameDataModelTests` for the builds and the update's end, `PhrasesModelTests` for the phrases' list and its ask, `OverlayHotkeyModelTests` for the pick's keys and the app's answers, `OverlayFollowerTests` for when the overlay shows and the process ends, and `OverlayModelTests` for the reading and the overlay's window styles. The handshake itself is tested in `Protocol/PipeClientTests.cs`. The overlay drawn over a window, letting a click through and leaving the focus, was checked by hand on the published executable (`docs/app-measuring.md` "The UI Executable").
