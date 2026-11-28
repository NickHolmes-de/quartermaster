# The Game

What the app may do to the game, and how it treats what it reads from it. Nothing touches the game's process, so that Easy Anti-Cheat has nothing to object to (`CLAUDE.md` "Ground Rules"), and the telemetry and `Game.log` are input from outside the app, which a patch can change at any time, so they are bounded and checked. Requirements are written as `docs/security/README.md` "How a Requirement Is Written" says; this document's prefix is `GAME`. The threats these answer are T1 to T6 and T12, from `[Voice]` T7 and T8, and from `[Overlay]` T34, in `docs/security/threat-model.md`.

## Nothing Touches the Game

> **GAME-1** `[Ledger]` The app MUST NOT open the game's process with any access right but `PROCESS_QUERY_LIMITED_INFORMATION` and `SYNCHRONIZE` (T6).

> **GAME-2** `[Ledger]` The app MUST NOT read or write the game's memory, load anything into its process, hook it, or install a driver (T6).

> **GAME-3** `[Ledger]` The app MUST open the game's files (`Game.log`, and the archive the bindings come from) read-only, sharing read, write and delete, so that the game's writes, its log's rotation and a patch are never blocked (T5, T6).

> **GAME-4** `[Ledger]` The app MUST NOT write into the game's installation folder or its user folder, with one exception: on the player's command, it MAY append the telemetry lines that are missing to the channel's `user.cfg`, creating the file when it is missing, and MUST NOT change or remove a line already there (T5, T6). `user.cfg` is the player's own file, which the game reads at its start and which is the documented way to switch the service on.

## The Telemetry

> **GAME-5** `[Ledger]` The telemetry client MUST connect only to `127.0.0.1`, and only while the game's process runs (T1, T6).

> **GAME-6** `[Ledger]` The telemetry client MUST refuse a message larger than a bound it names, set well above the largest message recorded (T2).

> **GAME-7** `[Ledger]` A refused or unreadable message MUST end only its connection, which is retried with a growing wait, never the app (T2).

## `Game.log`

> **GAME-8** `[Ledger]` The `Game.log` reader MUST bound the length of a line it holds, and treat a longer line, or one that is not valid UTF-8, as unrecognised (T4).

> **GAME-9** `[Ledger]` The `Game.log` reader MUST notice the file truncated or replaced, and read the new file from its start (T4).

## What Is Not Recognised

> **GAME-10** `[Ledger]` A telemetry field or a `Game.log` line the app does not recognise MUST be skipped and counted, never guessed at, so that a patch can't make the ledger record a value it misread (T2, T3, T4).

## Text From the Game

Locations, contract titles, factions and, on 5.0, other players' names come from the game, and some of that text was chosen by other players.

> **GAME-13** `[Ledger]` The console report MUST replace every control character (Unicode category Cc, which holds the escape character, and the bidirectional controls) in text from the game before it writes it, so that the text can't move the cursor, rewrite the screen, set the clipboard or reorder what is shown (T12).

## The Overlay

Written in full when Phase 3 is planned.

> **GAME-14** `[Overlay]` The overlay MUST be a window of its own process that draws nothing into the game's window, its frames or its process, MUST let every click through and MUST never take the focus, so that it changes nothing the game sees (T6, T34).

## Acting in the Game

Written in full when Phase 2 is planned.

> **GAME-11** `[Voice]` The app MUST send an action only on the player's command, an action the LLM chose only once the code has checked it against the game's actions, and a destructive action only once the player has confirmed it by voice (T7).

> **GAME-12** `[Voice]` The app MUST send scan codes only while the game's window has the focus (T8).
