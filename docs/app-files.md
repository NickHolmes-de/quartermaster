# The App's Files

The part of the background app (`docs/app.md`) on the files it writes: where they live, how the ledger's file is shared, the settings and the app's log.

## Where Its Files Live

Every file the app writes is in its folder under the player's local application data, `%LOCALAPPDATA%\Quartermaster`, from `Environment.SpecialFolder.LocalApplicationData` (DATA-1). That folder is neither synced nor backed up by default, and belongs to the player's account alone (T15, T19).

| File | What it is | Written by |
|---|---|---|
| `ledger.jsonl` | The ledger: its records, one JSON object a line (`docs/ledger.md`) | The background app and `label` |
| `quartermaster.log` | The app's log, started afresh at each start | The background app |
| `quartermaster.1.log` | The previous run's log | The background app, at its start |
| `settings.json` | The settings | The background app, from the tray menu, and `voice pick`, `voice clear` and `voice output` |
| `cache\` | The telemetry definitions per channel (`docs/telemetry-signals.md` "The Definitions") | Any part that loads them |
| `clips\` | The prerecorded clips, with `clips.txt` naming each one's words and voice (`docs/voice-speaking.md` "The Clips") | `quartermaster voice clips` |
| `spelled-words.txt` | Each word the speaking voice has spelled out, with its count, and its temporary file while it is written (`docs/voice-speaking.md` "The Speaking Voice") | The background app, once voice has loaded |
| `places\<CHANNEL>.json` | The store of places for a channel, built from the player's own `Data.p4k` (`docs/locations.md` "The Store"), and its temporary file while it is written | `quartermaster places update` |

- **SQLite's DLL is not here**: `sqlite3.dll`, sqlite.org's prebuilt 3.54.1 for Windows x64, ships beside the executable, as the speech-to-text's DLLs do (ADR 0031). `scripts/publish.ps1` copies it there through `scripts/get-sqlite.ps1`, which downloads and checks it into `artifacts/tools/`, and `Quartermaster.Store`'s build copies it from there into the build's output, so that the tests load it as the app does; a build without it fails, naming the script. `SqliteLibrary` checks its SHA-256 before it first loads it, by its full path (DEV-13).
- **The folder is created with `Directory.CreateDirectory`**, and takes the access Windows gives a new folder there. The app sets no access list on it or its files (DATA-2).
- **The speech model is here**, as `ggml-base.en.bin` (`docs/voice-listening.md` "The Speech Model"), and **the speaking voice's files** in `kokoro\` here: `model.onnx`, `voices.bin`, `tokens.txt` and `lexicon-gb-en.txt` (`docs/voice-speaking.md` "The Speaking Voice"). `quartermaster setup` fetches them on the player's consent, or the player places them by hand (`docs/voice.md` "Setting Voice Up"). The background app only reads them, and checks them before each load.
- **A download not yet checked** is a temporary file here, `<name>.<random>.download`, and Kokoro's archive is unpacked into a temporary folder here, `kokoro-setup.<random>`. Both are deleted once setup is done with them, and one a crash left behind is deleted at the next setup.
- **The cache is here.** `AppFolder.Cache` is `cache\` in the app's folder, so that the app writes nothing beside its executable. The executable hands it to `TelemetryDefinitions`, so that the telemetry code knows no folder of the app's.
- **No file of the app's is in the game's folders** (GAME-4), and the app opens the game's files read-only, sharing read, write and delete (GAME-3).
- **The project's Claude settings deny reading the folder** (DEV-8): `.claude/settings.json` holds `Read(~/AppData/Local/Quartermaster/**)` among its denied permissions.

## The Ledger's File

The background app writes the ledger while the game runs, and the console commands read it at any time, and `label` appends its answers to it. So the file is opened only for as long as one read or one write takes, by one process at a time.

- **A write** opens the file for appending with no sharing (`FileShare.None`), writes the whole batch, flushes it through to the disk (`Flush(flushToDisk: true)`), and closes it. Only then are the records recorded (DATA-8). No sharing means at most one writer at a time, whichever process it is (DATA-11).
- **A write starts on a line of its own**: when the file does not end with a line break, as after a crash in the middle of a write, a line break is written first, so that the torn record stays a line apart and the next is whole.
- **A read** opens the file for reading, sharing read only (`FileShare.Read`), reads it from start to end, and closes it. A writer can't open it meanwhile, so a read never sees half a write, and an unterminated last line is a torn record, set aside, and counted (DATA-9).
- **A read takes the file in chunks** of 64 KB through a pooled buffer (`LedgerFile.ReadAsync`), as `GameLogReader` reads `Game.log`, so that no read holds the whole file or puts it on the large object heap, though voice reads the ledger at every query. The lines are parsed as each chunk comes, in a synchronous helper over its bytes; only a line begun in an earlier chunk is copied, into a pooled carry. The pooled buffers are cleared as they go back, since they held the player's data.
- **Each line is parsed once**: its `kind` and `format` are checked in one pass that decodes neither (`ValueTextEquals`), so that a kind or format this app doesn't know is set aside without being parsed, and then the record is deserialised. A time is parsed from a stack buffer, and a field whose values are a closed set (`kind`, `state`, `seat` and the rest) reads a value the app names as the app's own constant (`LedgerNameConverter`), so that loading the ledger makes no string for either and holds no duplicates.
- **A batch is built in one buffer** that the writer keeps, with its JSON writer, and resets for the next batch, and a time is formatted as UTF-8 on the stack, so that a write makes no string of its own. The file's bytes are as before.
- **A busy file** is opened again every 50 ms for up to 5 seconds. Years of play load in well under a second (`docs/brief.md` "The Ledger"), so the wait is short. A write that still fails, or fails for another reason, such as a full disk, keeps its records in the queue for the next batch, logs the exception by its type (DATA-6), and shows a problem in the tray. A read that still fails ends the command with exit code 1.
- **A write that fails part-way leaves nothing behind**: the file's length is noted once it is open, and a failed write sets it back to that length before the error goes on, so that the lines that reached the disk are not there twice when the queue is written again. When the disk refuses that too, the lines stay, and the derivations take them as repeats: a `session.start` at the open session's start is the same session, and a session that is there twice keeps its first, so that one repeated record never stops the report.
- **Nothing rewrites a record** (DATA-10). A label is a later record of its own, which `label` appends. No part of the app opens the file for anything but appending and reading, and setting a failed write back removes only the bytes that write added.

## The Settings

`settings.json`, read at the start of each process, and by the background app again as voice loads and each time the file changes (`docs/voice.md` "Loading Voice"), and written by the background app when the player changes one from the tray menu, and by `voice pick`, `voice clear` and `voice output`.

- **What they hold**: whether the app starts with Windows (on unless the player turned it off), whether debug lines are logged (off), the game's folder, as an override for when Windows refuses the process's path (`docs/game.md` "The Folder and the Channel"), and for voice the push-to-talk buttons (`privateButton`, `sharedButton`) the chat's mute key (`muteKey`, `f13`), as `docs/voice-listening.md` "Picking a Button" says, the playback device's ID (`playbackDevice`, Windows' default when absent, and not written then), as `docs/voice-speaking.md` "Where the App Speaks" says, and whether the callouts and the debriefs play (`callouts`, `debriefs`, both on), as `docs/voice-callouts.md` "Silencing" says.
- **Each write reads the file again and changes only its own setting** (`SettingsStore.Update`), so that the background app and a console command never overwrite each other's change.
- **Written with source-generated `System.Text.Json`**, with no reflection, each push-to-talk button flat (`ButtonSetting`, its kind and every kind's fields), mapped once to the union `PushToTalkButton` as the file is read and back as it is written, so that a file written before the union reads and writes back unchanged (a test checks both kinds), and the union itself, which the generator can't write, stays out of the contract as an internal property, through a temporary file that is flushed to disk (`Flush(flushToDisk: true)`) and then replaces the old one, so that a crash or a power cut leaves the old settings or the new, never half of either.
- **A file that is not settings** (a `JsonException`) is logged by the exception's type, left as it is, and the defaults are used until the player changes a setting, which replaces it.
- **A file that can't be read for now** (`IOException`, `UnauthorizedAccessException`), as while an antivirus or backup tool holds it, is logged by the exception's type and never replaced: at the start the defaults are used; a change reads it once more after 100 ms, and when it still can't be read, writes nothing and is not kept, as a file that can't be written is not; and loading voice keeps the settings the app already holds. So a passing lock never costs the picked buttons, the mute key or the game's folder.
- **No secret is ever a setting** (DATA-15, from Phase 2).

## The App's Log

The background app logs to `quartermaster.log` through `AppLog` (`src/Quartermaster.Core/Logging/AppLog.cs`), which keeps the previous run's and writes the profile folder as `%USERPROFILE%`. It stays on `AppLog` rather than `Microsoft.Extensions.Logging` (#35), since the app is not on the Generic Host ("The Wiring" in `docs/app-wiring.md`), no package is needed, and it already meets the ground rules.

- **What happened, and no values** (DATA-5): kinds, counts and durations, never an amount, a name, an ID, a location, or a frame or line. An exception that may carry input is logged by its type and the method that raised it (DATA-6). `AppLog.Describe` gives that text, with the method taken from the stack trace's first line up to its parameters, and the same for the exception within it. `AppLog.Error` writes an exception only through it, and no call logs an exception's message.
- **The first line names the version**, `0.4.0+<sha>`, with `.dirty` for a build from uncommitted changes, as `Directory.Build.props` stamps it. The app reads it from `BuildVersion.Informational`, a constant the project's `WriteBuildVersion` target generates after the SDK has stamped the informational version, so that nothing reads an attribute at run time. A test checks the constant against the assembly's informational version.
- **The garbage collections** of each generation since the app started are written as the app starts, every 5 minutes and at the shutdown's first step (`CollectionCounts`), as `Garbage collections: gen 0 N, gen 1 N, gen 2 N`, so that "Measuring" in `docs/app-measuring.md` can read them.
- **A line is put together once**: the time, formatted into it, the level and the message are copied into one buffer on the stack, or a rented one for a long line, and written in one call, since the writer flushes at each, so that a line makes no string of its own.
- **A line after the log is closed** is dropped: `Dispose` sets a flag under the writer's lock, and a later line does nothing, so that a thread that logs late, such as the telemetry connection's while the app shuts down, never throws.
- **A line that can't be written** (`IOException`, `ObjectDisposedException`), as on a full disk, is dropped too, and the next is tried, so that a part that logs inside its own catch, as the dispatcher, the scheduler, the input queue, the ledger's writer and the shutdown do, never throws a second time and ends its loop.
- **The console commands log to the console**, as `telemetry-watch` does, and never to `quartermaster.log`, so that a command never rotates the background app's log.
