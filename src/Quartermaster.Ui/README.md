# Quartermaster.Ui

The UI executable: a NativeAOT program of its own, on Avalonia 12 with compiled bindings only, that holds the app's windows and is a facade over the background app, which it reaches over the pipe (ADR 0043). Only the background app starts it, from the tray's "Settings…". So far it shows one window, which says whether it reached the background app. How it runs is `docs/app.md` "The UI Executable".

## Entry Points

- `Program`: the single instance (`UiInstance`), then Avalonia's Windows platform, Skia and HarfBuzz.
- `App`: opens the window and runs the link to the background app while it is open.
- `Link/BackgroundLink`: the handshake through `Quartermaster.Core`'s `PipeClient`, holding the connection, and trying again while no app answers, with its states in `Link/LinkState`.

## Folders

- `Link/`: the link to the background app and its states.
- `Native/`: the Windows calls beside Avalonia's, through `LibraryImport`.

## Dependencies

- **References**: `Quartermaster.Core`, for the pipe's protocol, and Avalonia's packages (`Avalonia`, `Avalonia.Win32`, `Avalonia.Skia`, `Avalonia.HarfBuzz`, `Avalonia.Themes.Fluent`).
- **Must not reference** the background app's project, `Quartermaster`, or the layers between (ADR 0011): what it shows comes over the pipe.
- **Must not be referenced** by any project but the tests: it is an executable.

## Tests

`tests/Quartermaster.Tests/Ui/`: `Link/` for the link's states. The handshake itself is tested in `Pipe/PipeClientTests.cs`, beside the server's.
