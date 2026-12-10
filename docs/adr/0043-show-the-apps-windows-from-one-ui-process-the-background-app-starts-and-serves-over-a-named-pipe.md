# Show the App's Windows From One UI Process the Background App Starts and Serves Over a Named Pipe

## Status

Accepted, 2026-12-07. Its "in the player's session" point is superseded by 0048, since folded; `docs/app-pipe.md` "The Pipe" governs it.

## Context

The milestone Choosing the UI settles the technology and shape of the app's windows: the settings, the report window and the overlay. Its scope asks that the player meets one app and starts one thing from one place, never a set of executables to tell apart. It answers #325 (how a player sets the app up) and #31 (where the overlay's rendering comes from). #32 (Easy Anti-Cheat's view of a window over the game) is answered by its own task.

ADR 0019, still proposed, chose a separate WinUI 3 setup app that writes the settings file, which the background app would watch. The developer replaced its milestone, The Setup App, with Choosing the UI, Package and Install, The Settings and Phase 3: The Overlay, and decided that this milestone's ADR supersedes or rejects it (#325). The developer then set out a process architecture in conversation: the background app as it is today, a UI executable that holds the setup screens and the overlay and is a presentation facade over the background app, and later the Stream Deck plugin over the same channel. This ADR records it with the points the developer agreed in the same conversation.

What bounds the choice:

- **NativeAOT**: no reflection, every AOT and trim warning fixed (`CLAUDE.md` "Ground Rules"). WinForms and WPF are out (ADR 0001).
- **The background app's targets**: memory flat over a session, few collections, under 0.5 % of a core (`docs/brief.md` "Runs on Its Own"). A UI framework in its process would sit in that working set for as long as the app runs.
- **The overlay**: transparent, kept on top, letting every click through, never taking the focus, and drawing nothing into the game (GAME-14, `docs/brief.md` "The Overlay").
- **The channel**: reachable only by the player's own processes, never a port a web page can reach (LOCAL-11). LOCAL-11 also says it carries readings out only and takes no command, which a settings window can't meet.
- **The settings today** are written by the background app and the console commands alike, each re-reading the file and changing only its own setting (`SettingsStore.Update`, `docs/app-files.md` "The Settings"). Nothing tells the running app that a console command changed one.

## Decision

**The app's windows live in one UI executable, which only the background app starts and which does nothing substantive itself: it sends each change and action to the background app over a named pipe that only the player's account can open, and the background app is the only writer of the settings.**

- **Two processes, one entry point.** The background app keeps the tray, the Run key, the recording, voice and the LLM, and is the one thing the player starts: the Run key, the Start menu's shortcut and a second start all lead to it. The UI executable is started by the background app alone: by the tray's "Settings…", and later by the overlay's hotkey and the report. So the player never chooses between executables, the UI framework stays out of the background app's working set, and a fault in a window can't stop the recording.
- **The UI executable holds the settings window, the report window and the overlay.** It is a facade: what it shows comes from the background app, and what it changes goes to it. It runs only while one of its windows is shown, and has a single instance of its own, so that a second start brings the open window forward.
- **The background app is the only writer of the settings.** The UI sends a change. The background app applies it on its dispatcher, writes it with `SettingsStore.Update`, and sends the new state to every connected window, so that the window shows what was written and the tray and the window never disagree. No file watch is needed, and a change takes effect without a restart. The console commands keep writing the file as now, for the developer.
- **The Anthropic key is the one exception.** The UI hands it straight to Windows' Credential Manager (DATA-15), so that it never crosses the pipe, and tells the background app only that the key changed.
- **Actions run in the background app** where they outlive a window or touch what it holds: the downloads, the store of places' update, sending and testing the mute key. Their progress is sent back over the pipe. Picking a push-to-talk button reads Raw Input in whichever process The Settings' design finds simpler, since the background app already reads the buttons.
- **The channel is a named pipe** in the player's session, whose access list admits only the player's account, created as the first instance of its name so that another process can't stand in for the app. Its messages are a length prefix, then JSON through a source-generated `JsonSerializerContext`, with a bound on a message's length. Each side's first message carries the protocol's version, and a mismatch closes the connection with a reason, so that a UI and a background app from different builds refuse each other clearly. LOCAL-11 is revised to say this: commands are taken, from the player's own processes only, since anything that can open the pipe can already write the settings file. A command that sends an action to the game is a matter for LOCAL-10 and the Stream Deck's phase, not this channel.
- **The console commands stay a face of the background executable** (`docs/app.md` "One Executable, Two Faces"), since they run without the background app and the scripts and tests use them. Where they live once the settings window covers them is The Settings' choice.
- **Borderless windowed only.** An overlay in a process of its own can't draw over an exclusive-fullscreen game without touching the game, so exclusive fullscreen is not supported, and the overlay says nothing over it.
- **Avalonia 12, with compiled bindings only, is the UI framework**, for the settings window, the report window and the overlay, pinned in `Directory.Packages.props` when the UI executable is first built. It publishes under NativeAOT, has the control set and layout a dozen pages need, scales with DPI, and draws transparent windows kept on top. The window styles the overlay needs (`WS_EX_LAYERED`, `WS_EX_TRANSPARENT`, `WS_EX_NOACTIVATE`, `WS_EX_TOOLWINDOW`) are set on its window handle through `LibraryImport`. Its native renderer, Skia with HarfBuzz, ships beside the executable as the other native DLLs do (ADR 0013, ADR 0031).
- **The placeholders prove it before the milestone is done**: the UI executable published by `scripts/publish.ps1` with no AOT or trim warning, its size and start time noted; a settings window that switches Callouts over the pipe; and an overlay that shows one reading over the game, with the UI process's working set and CPU measured beside the game.
- **The UI process gets targets of its own**, proposed from those measurements for the developer to accept, since the overlay runs for a whole game session beside the game.
- **The overlay's fallback is Direct2D and DirectWrite** in the same UI executable, through source-generated COM interop, if Avalonia's overlay costs more beside the game than the developer accepts. The settings and report windows keep Avalonia either way.
- **This supersedes ADR 0019** in full: its separate setup app is kept as the UI executable, but not its WinUI 3, its file as the contract, its file watch, or its start of the setup app beside the background app's.

## Alternatives

- **The settings file as the contract**, written by the UI and watched by the background app (ADR 0019). Not chosen: two paths for one change, a reload the app learns of late and can't refuse, and a window that can't know what was taken.
- **WinUI 3** (ADR 0019's choice). Not chosen: its windows can't readily be made transparent per pixel and click-through, which the overlay needs, so the overlay would need a second framework, and an unpackaged, self-contained publish puts the Windows App SDK's runtime of many files beside the executable.
- **Win32 by hand**, through `LibraryImport`, as the tray is. Not chosen: no package and the smallest cost, but every control, layout and DPI change is hand-written, which suits three fields, not a dozen pages and a report.
- **The developer's own Vulkan engine** for the overlay (#31). Not chosen: it is not known to build under NativeAOT, a Vulkan device costs memory beside the game, and using it means publishing it. Direct2D is the lighter fallback.
- **Direct2D and DirectWrite for every window.** Not chosen first: light and AOT-clean, but the settings' controls and the report's tables are written from scratch. It stays the overlay's fallback.
- **A page in the player's browser**, served on `127.0.0.1`. Not chosen: an endpoint every process and web page on the PC can try to reach, which ADR 0008 kept the app off.
- **The windows in the background app's process.** Not chosen: the framework would sit in the working set the brief bounds for as long as the app runs, and a fault in a window could stop the recording.
- **The UI as a face of the one executable** (`quartermaster ui`), as the console commands are. Not chosen: the background executable would carry the framework's code and its build would carry the framework's AOT warnings, for no gain to the player, who starts neither executable directly.
- **The console commands moved into the UI executable.** Not chosen now: as a facade it would need the background app running for every command, which the scripts and tests don't assume. The Settings decides their home.

## Consequences

- The app ships as two NativeAOT executables, with the framework's native DLLs beside them. `scripts/publish.ps1` publishes both and runs the privacy scan over both. The brief's "one native executable" then reads as one background executable beside the UI executable, and `docs/brief.md` says so once this ADR is accepted.
- Avalonia becomes a package of the solution: the developer's acceptance of this ADR is the decision to add it.
- The background app gains a pipe server, its messages and their handling on the dispatcher, which runs for as long as it does. The pipe is closed in the shutdown's first step.
- LOCAL-11 and T33 are revised for a channel that takes commands from the player's own processes. The threat model gains the UI process as a process of the player's that handles the Anthropic key, under DATA-15 and DATA-22.
- The UI process has its own targets beside the game, measured by `scripts/measure.ps1` or a switch of it.
- A setting changed by a console command still reaches the running app only at its next start or voice's next load, as today, since only the pipe tells the background app of a change.
- Exclusive fullscreen has no overlay, which `docs/brief.md` "The Overlay" already says.
- The Stream Deck plugin, in Phase 4, uses the same pipe and protocol, with LOCAL-10's authentication before any command that acts in the game.
