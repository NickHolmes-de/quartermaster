# MagsUI

The UI executable, `MagsUI.exe`: a NativeAOT program of its own, on Avalonia 12 with compiled bindings only, that holds the app's windows and is a facade over the background app, which it reaches over the pipe (ADR 0043). Only the background app starts it, from the tray's "Settings…" and "Overlay". So far it shows the settings' placeholder, which says whether it reached the background app and switches the callouts through it, and the overlay's placeholder, which shows one reading over the game. How it runs is `docs/app.md` "The UI Executable".

## Entry Points

- `Program`: the single instance (`UiInstance`, its mutex named by `Contract.UiMutexName`), `--overlay` (`Contract.OverlayArgument`), then Avalonia's Windows platform, Skia and HarfBuzz.
- `App`: opens the window unless started for the overlay alone, runs the link to the background app, shows or hides the overlay as the app says (`OverlayFollower`), and ends the process once neither is shown.
- `OverlayWindow`, with `OverlayModel`: the overlay, with GAME-14's window styles set on its handle.
- `Link/BackgroundLink`: the handshake through a `PipeClient` of `Mags.Protocol`'s, on the pipe `Contract.PipeName` (`ForTheBackgroundApp`), reading and sending through the `UiEnd` it opens, holding the connection, and trying again while no app answers, with its states in `Link/LinkState`.

## Folders

- `Link/`: the link to the background app and its states.
- `Native/`: the Windows calls beside Avalonia's, through `LibraryImport`.

## Dependencies

- **References**: `Mags.Protocol` alone of the app's projects, for the pipe's protocol, and Avalonia's packages (`Avalonia`, `Avalonia.Win32`, `Avalonia.Skia`, `Avalonia.HarfBuzz`, `Avalonia.Themes.Fluent`).
- **Must not reference** a project under `src/Backend/`: what it shows comes over the pipe. `scripts/check.ps1` fails on a reference from `src/UI/` to anything but `src/Shared/` (`docs/app-wiring.md` "The Projects").
- **Must not be referenced** by any project but the tests: it is an executable.

## Tests

`tests/Mags.Tests/MagsUI/`: `Link/` for the link's states, `OverlayFollowerTests` for when the overlay shows and the process ends, and `OverlayModelTests` for the reading and the overlay's window styles. The handshake itself is tested in `Protocol/PipeClientTests.cs`. The overlay drawn over a window, letting a click through and leaving the focus, was checked by hand on the published executable (`docs/app-measuring.md` "The UI Executable").
