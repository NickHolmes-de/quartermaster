# Install, Update and Uninstall the App With Velopack, Per User, Apart From Its Data

## Status

Accepted, 2026-12-07. Its "The uninstall hook sets `Local\Mags.Quit`, then waits" point is superseded by 0046, since folded; `docs/app-install.md` "Uninstalling" governs it.

## Context

The milestone Package and Install gets the app onto a player's PC, keeps it current and takes it off again. It is achieved when a fresh PC gets the app from one installer, the app updates itself to a newer release, and it uninstalls cleanly. Install is only that: what the player sets is The Settings' milestone. The developer's starting ideas were Velopack, and no code signing at first. Neither was decided (#565).

What is installed is what ADR 0043 left the app with, under the names #563 chose: the background executable `Mags.exe`, the UI executable `MagsUI.exe`, Avalonia's native DLLs, the pinned `whisper.cpp`, sherpa-onnx and SQLite DLLs, and the game's lexicon, all published by `scripts/publish.ps1` into one folder.

What bounds the choice:

- **NativeAOT**: no reflection, and no AOT or trim warning (`CLAUDE.md` "Ground Rules"). An updater's library runs inside the background app.
- **The app's data**: the ledger, the settings, the log and voice's models (about 720 MB) are in the app's folder under `%LOCALAPPDATA%` (`docs/app-files.md` "Where Its Files Live"). That folder is local, never roaming, so that nothing of the player's is synced (DATA-1). No install, update or uninstall may reach it unasked.
- **One thing to start** (ADR 0043): the Run key, the Start menu's entry and a second start all lead to the background app.
- **Recording**: the background app records every session, so an update must never stop it while the game runs.
- **Publishing is not decided** (`docs/brief.md` "Phases"), and the repo is public. A package on GitHub's releases would publish the app.
- **The Visual C++ runtime**: `whisper.cpp`'s DLLs need it (`docs/voice-listening.md` "The Speech Model"). The game's installer usually puts it on the PC, but nothing checks that.
- **Windows 11 24H2**: before it, the background app opens a console window that stays open (#39).

What Velopack is, from its documentation (docs.velopack.io), at its stable 1.2.161:

- **A per-user installer**, `Setup.exe`, that needs no elevation. It installs into `%LOCALAPPDATA%\<packId>`, with the app in `current\` and Velopack's `Update.exe` beside it. `Setup.exe --installto` can move it.
- **Uninstalling removes that whole folder**, with anything the app wrote into it, and the shortcuts and the entry in Windows' installed apps. A hook, `OnBeforeUninstallFastCallback`, runs the app first, for at most 30 seconds, with no UI.
- **Updates**: `UpdateManager` checks a source (a folder, a plain HTTP host, or GitHub's releases), downloads the package, and checks its size and SHA-1, and SHA-256 where the feed gives it. Nothing signs the feed. `WaitExitThenApplyUpdates` applies an update once the app has exited, and can restart it. By default, an update already downloaded is applied at the app's next start (`SetAutoApplyOnStartup`).
- **Packing**: `vpk pack`, a .NET tool, packs a published folder. `--mainExe` names the entry executable, `--shortcuts` picks the shortcuts (Desktop and the Start menu by default), `--framework vcredist143-x64` installs the Visual C++ runtime if it is missing, `--runtime win10.0.26100-x64` refuses an older Windows, and `--signParams` signs. Versions are SemVer 2 with three parts.

What a spike measured for this ADR: a console program referencing `Velopack` 1.2.161, calling `VelopackApp.Build().Run()` and `UpdateManager` with a folder source, published under NativeAOT for `win-x64` on .NET 11 with no AOT or trim warning. Its one warning was CA1416, which names the hook as Windows-only. The package brings no dependency of its own. The executable grew from 0.9 MB to 7.9 MB, most of it `HttpClient`, which the background app already has.

## Decision

**The app is installed, updated and uninstalled with Velopack, per user and without elevation: in a folder of its own, apart from the player's data, which nothing of Velopack's can reach. It is updated from a feed only the settings name, applied only while the game isn't running, and unsigned until the app is published.**

- **Velopack 1.2.161**, the package and the `vpk` tool at the same version. `vpk` is pinned as a local tool in `.config/dotnet-tools.json`, from nuget.org under package source mapping (DEV-9). Accepting this ADR is the developer's decision to add both.
- **`VelopackApp.Build().Run()` is the first line of the background app's `Main`**, before the single instance's mutex, so that Velopack's hooks run and exit without starting the app. `SetAutoApplyOnStartup(false)` is set, so that only the app decides when an update is applied. `MagsUI.exe` doesn't call Velopack: it is only started by the background app.
- **The install folder is `%LOCALAPPDATA%\MagsApp`** (`--packId MagsApp`), and the app's data stays in its own folder, `%LOCALAPPDATA%\Mags` (#568). So an update replaces only `current\`, and uninstalling deletes only `MagsApp`. The shortcut and the installed apps' entry say "Mags" (`--packTitle Mags`).
- **A guard backs the folders' split.** At its start, before it opens its log, the background app works out the install's root: the parent of its executable's folder when that folder is Velopack's `current\`, otherwise the executable's folder. If the data folder is that root, is inside it, or holds it, the app shows a message box that says why, with no path, and exits. So a changed pack ID can never put the ledger where an uninstall would delete it, and the refusal is never written into the folder it refuses.
- **The running app gets two named events beside its mutex**, as the UI's single instance has (`docs/app.md` "The UI Executable"): `Local\Mags.Show` and `Local\Mags.Quit`. The background app waits on both. Show opens the settings window. Quit takes the same path as the tray's "Quit" (`AppShutdown.ShutdownAsync`, `docs/app.md` "Shutting Down").
- **Uninstalling keeps the player's data.** The ledger and voice's models outlive a reinstall, and the hook can't ask the player. Taking the data away is the player's to do by hand, and the documents say where it is. The uninstall hook:
  - sets `Local\Mags.Quit`, then waits for the background app's mutex to be released, for at most 20 of Velopack's 30 seconds, so that no write to the ledger is cut off;
  - deletes the Run key's value when it names this install, so that Windows doesn't start a missing executable at the next logon.
- **One shortcut, in the Start menu's root** (`--shortcuts StartMenuRoot`), to the background app, and none on the desktop. A start with no arguments that finds the app running sets `Local\Mags.Show` and exits, so that the shortcut always does something the player can see. Today, a second start exits with no sign. A start with a console command, the tray's own included, or with a Velopack hook's argument doesn't set it.
- **The Run key stays the app's own**: its first start writes it, the tray's "Start with Windows" owns it, and a start with the choice on writes the key again when it names another path (`docs/app.md` "The Process"). The installed path, `current\Mags.exe`, stays the same across updates.
- **The update feed is a folder or URL that the settings name, `updateFeed`, with none by default.** With none, the app never looks for an update. The developer points it, by hand, at the folder `scripts/pack.ps1` writes or at one of their own. So the feed's path is never in the repo or the executable. Publishing decides the default feed, such as GitHub's releases, in an ADR of its own.
- **The app looks for an update** at its start and each time the game stops, and downloads it in the background. That way a check never runs during play, and a local folder costs nothing to read.
- **An update is applied only while the game isn't running**, in one of two ways:
  - **At the app's start**, when an update is already downloaded, the game isn't running and no UI is running. A UI can outlive the background app with its window open (`docs/app.md` "The UI Executable"), so the start checks whether `Local\MagsUI` is held, and leaves a UI that is running to the tray.
  - **From the tray**: the item "Update to <version>", shown while an update is downloaded and the game isn't running. A click asks the UI to close over the pipe, waits for its mutex to be released, then shuts down as at "Quit" and Velopack applies the update and restarts the app.

  An update never stops a session, and a UI never outlives one. The two executables come from one package, so the pipe's version handshake stays a safeguard that never refuses an installed copy.
- **`--framework vcredist143-x64`**: the installer installs the Visual C++ runtime if it is missing, so that voice works on a PC the game's installer hasn't prepared.
- **`--runtime win10.0.26100-x64`**: the installer refuses Windows before 11 24H2, so that #39's console window can't happen on an installed copy.
- **The package's version is `<Version>` from `Directory.Build.props`**, three parts with no build metadata. The commit stays in the executables' informational version.
  - `scripts/pack.ps1` refuses a build with uncommitted changes, and a version that isn't above the latest in `artifacts/releases/`, the folder it packs into. `vpk` reads that folder's earlier releases to make each update's delta, so it is the developer's feed, or the one they copy from.
  - The patch number is raised by hand for each release, and the minor number stays the milestone's ("Working Conventions").
- **`scripts/pack.ps1` packs what `scripts/publish.ps1` publishes**: it runs the publish, with its privacy scan (DEV-6), then `vpk pack` into `artifacts/releases/`, which is never committed.
- **Unsigned for now.** A package the developer builds on their own PC carries no mark of the web, so SmartScreen doesn't stop it. Signing, such as Azure's Artifact Signing, which `vpk` supports, is decided with publishing, since a downloaded, unsigned `Setup.exe` is what SmartScreen warns about.

## Alternatives

- **MSIX.** Not chosen: the package must be signed even to sideload, so self-signing means installing a certificate. Its container also redirects writes under `%LOCALAPPDATA%`, which moves the app's folder out of sight. Its updates come from a store or an App Installer file.
- **Inno Setup or WiX**, an installer alone. Not chosen: each installs and uninstalls well, but has no updater, so the app would need one of its own: a download, a check, the swap of a running executable and a restart, all hand-written and security-critical.
- **A zip.** Not chosen: no Start menu entry, no entry to uninstall from, no runtime check, and updates by hand.
- **Squirrel.Windows**, Velopack's predecessor. Not chosen: no longer maintained.
- **winget.** Not chosen now: it needs a public manifest and a published installer, so it waits for publishing, and it doesn't update the app by itself.
- **Velopack's default pack ID, the app's name.** Not chosen: the install folder would then be the data folder, and an uninstall would delete the ledger.
- **The data moved into roaming `%APPDATA%`**, which Velopack doesn't touch. Not chosen: roaming data can be synced, which DATA-1 rules out, and voice's models are too large to roam.
- **GitHub's releases as the feed now.** Not chosen: it publishes the app, which is not decided.
- **The feed compiled into the executable.** Not chosen: the developer's folder would be in the binary and the repo, which the privacy rule forbids.
- **Applying an update as soon as it is downloaded.** Not chosen: it would stop the recording in a session.
- **Velopack's own apply at start** (`SetAutoApplyOnStartup` left on). Not chosen: it runs before the app can see whether the game is running.
- **A shortcut on the desktop as well.** Not chosen: one entry is enough to start one thing.
- **Signing now.** Not chosen: it costs a certificate or a subscription and buys nothing while only the developer installs the app.

## Consequences

- `Mags.exe` grows by at most the spike's 7 MB, and likely much less, since most of it is `HttpClient`, which the app already holds. The first task measures it. The background app's start gains Velopack's hook check, and `measure.ps1` shows whether the working set moves.
- Velopack's `Update.exe` and the installer's stub are native code of Velopack's, shipped beside the app and run with the player's rights. The update feed is a new way for code to reach the PC, since a feed is trusted by its hashes alone. #566 brings the threat model and the requirements up to these before the code is built.
- `docs/app.md` gains the install, the update and the uninstall. "The Process" gains the two named events and the second start that opens the settings. `docs/app-files.md` gains the install folder beside the data folder, and the setting `updateFeed`. `CLAUDE.md` "Build and Test" gains `scripts/pack.ps1`.
- The pipe gains a message that asks the UI to close, and its protocol version goes up.
- #39 is resolved for installed copies by the installer's minimum Windows. A copy run from `artifacts/publish/` keeps the limitation.
- A copy run from `artifacts/publish/` and an installed one share the data folder and the single instance, so only one runs at a time. With "Start with Windows" on, whichever started last holds the Run key, and an installed copy's uninstall leaves a key that names the other copy.
- The console commands are not on the `PATH`: `Mags.exe` is in `current\` under the install folder. Their home is The Settings' choice (ADR 0043).
- The tasks that build it, one session each, in this order:
  1. Add the two named events, with Quit's shutdown and a second start with no arguments that opens the settings window.
  2. Add Velopack to the background app's start, with the folders' guard, the uninstall hook (Quit and the Run key), and `scripts/pack.ps1` with `vpk` as a local tool. Done when a package installs, starts and uninstalls cleanly, leaving the data folder.
  3. Look for, download and apply updates from `updateFeed`, by the rules above, with the tray's item and the pipe's message that closes the UI.
  4. Document the install for the developer: building a release, pointing `updateFeed` at it, and where the data stays after an uninstall.
