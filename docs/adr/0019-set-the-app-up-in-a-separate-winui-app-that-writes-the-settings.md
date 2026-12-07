# Set the App Up in a Separate WinUI App That Writes the Settings

## Status

Superseded by 0043, 2026-12-07.

## Context

Every setting is a console command today: `quartermaster setup` for the downloads, `voice pick private` and `voice pick shared` for the push-to-talk buttons, `voice mute-key` with `--send` and `--test` for the chat's mute key, `key set anthropic`, `voice check`, `places update` and `voice clips`. They do for the developer, since Phases 1 and 2 are for the developer's own use (`docs/brief.md`), but #156's run showed them to be long and arcane, with steps no other player would get through. Step 7 is one example: run `--send`, then click Discord's "Record Keybind" within 5 seconds.

The question was #325. It first recommended a setup page in Phase 3's report window. The developer turned that down: Phase 3 is the overlay over the game, which itself needs a hotkey, so setup can't wait for it or live in it. The developer proposed instead that setup is held entirely in a settings file, and that the setup app is a separate WinUI app that writes it.

WinForms and WPF are not AOT-compatible (ADR 0001), and the background app's own window code is Win32 through `LibraryImport` (`docs/app.md`).

## Decision

**The player sets the app up in a separate WinUI 3 app, which writes the settings file that the background app reads, and keeps the Anthropic key in Credential Manager as now.**

- **The settings file is the contract.** Everything the player sets is in `settings.json` in the app's folder (`docs/app.md` "Where Its Files Live", DATA-1): the buttons, the mute key, voice on or off, the callouts and the debriefs, and later the overlay's hotkey. The one exception is the Anthropic key, which stays in Windows' Credential Manager (#140, DATA-15) and is never written to the file.
- **The setup app is an executable of its own**, `Quartermaster.Setup`, a project in this solution: C#, WinUI 3 through the Windows App SDK, unpackaged and self-contained, and published with NativeAOT like the background app. It references the libraries it needs (`Core`, `Voice`, `Places`, `GameData`), never the background app's project (ADR 0011).
- **It writes the file by the rule the background app and the console commands already share**: read it again, change only the setting being set, and replace it through a temporary file (`SettingsStore.Update`), so that no writer overwrites another's change.
- **What is an action rather than a setting runs in the setup app**, through the same library code as the console commands: the downloads, with ADR 0016's consent as a page that lists them; picking a button, through Raw Input; sending and testing the mute key, through `SendInput`; the check of the phrases without a key; making the clips; and updating the store of places.
- **It opens from the tray** ("Settings…"), and by itself at the background app's start when voice has never been set up. The first time, it walks through its pages in order (downloads, buttons, mute key, key, places), and afterwards the same pages are the settings.
- **The background app watches the file** and applies a change without a restart. A change to voice's settings takes effect at once if voice is off, and otherwise by switching voice off and on by itself, so that the player never has to.
- **The console commands stay**, for the developer and the tests. The setup app replaces none of them.
- **It runs only while it is open**, so that the background app's working set, against the brief's targets, carries none of WinUI.
- **A spike comes before acceptance**: an empty WinUI 3 window, unpackaged, self-contained and published with NativeAOT through `scripts/publish.ps1` with no AOT or trim warning, its size and start time noted. If it fails, this ADR is not accepted, and the alternatives are weighed again.
- **The work is a milestone of its own**, The Setup App, after Phase 2 and before Phase 3, so that the overlay's hotkey is set up there.

## Alternatives

- **A setup page in Phase 3's report window** (#325's first recommendation). Not chosen: Phase 3 is the overlay over the game, which needs a hotkey of its own before it is any use, and setup would wait a phase for it.
- **A window in the background app's process.** Not chosen: the window's framework would sit in the working set the brief bounds for as long as the app runs, and a fault in the window could take the recording down with it.
- **Win32 by hand**, through `LibraryImport`, as the tray is. Not chosen: no package and AOT-clean, but every control, layout and DPI change is hand-written, which suits three fields, not a dozen pages.
- **Avalonia.** Not chosen first: AOT-capable, with a full control set and transparent windows the overlay could use too (#31), but not Windows' own controls, and not the developer's choice. It is the next to weigh if the spike fails.
- **A page in the player's browser**, served by the app on localhost. Not chosen: it opens a local endpoint every process and web page on the PC can try to reach, which ADR 0008 kept the app off for the same reason.

## Consequences

- The app ships as two executables, each NativeAOT. `scripts/publish.ps1` publishes both and runs the privacy scan over both. The brief's "one native executable" and ADR 0001's consequence of it then read as one background executable beside the setup app, and `docs/brief.md` says so once this ADR is accepted.
- The Windows App SDK becomes a package of the project, pinned in `Directory.Packages.props`, with whatever it puts beside the executable.
- The setup app handles the Anthropic key, so it comes under the key's requirements (DATA-15, DATA-22): a box that hides what is pasted, the key passed straight to Credential Manager, and never logged. The threat model gains the setup app as a process of the player's that writes the settings and the key.
- The background app gains a watch on the settings file and the reload, which it lacks today: a setting taken by a console command now takes effect only at voice's next switch-on.
- The milestones' order gains The Setup App between Phase 2 and Phase 3, so that by `CLAUDE.md`'s rule it is version 0.3, and the overlay 0.4.
- Players other than the developer can set the app up without a console. Phase 2's in-game checks still use the console commands.
