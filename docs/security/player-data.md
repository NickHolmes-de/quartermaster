# The Player's Data

Where the player's data is kept, what of it is kept, what the app's log may hold, how the ledger survives a crash, and what may leave the PC. Requirements are written as `docs/security/README.md` "How a Requirement Is Written" says; this document's prefix is `DATA`. What is personal data is `docs/brief.md` "Personal Data". The threats these answer are T3, T15 to T19 and, from `[Voice]`, T24 and T26 to T28 and T32, in `docs/security/threat-model.md`.

## Where It Is Kept

The folders that Windows and OneDrive sync or back up by default are the roaming profile, Documents and the Desktop. The local application data is none of them, and belongs to the player's account alone (T15, T19).

> **DATA-1** `[Ledger]` The app MUST keep its files (the ledger, its log and its settings) under the player's local application data (`Environment.SpecialFolder.LocalApplicationData`), never under the roaming application data, Documents, the Desktop or a folder OneDrive manages.

> **DATA-2** `[Ledger]` The app MUST NOT give any account access to its folder or its files beyond what Windows gives a new folder under the local application data.

## What Is Kept

The ledger keeps the record of play, and not who played, so that a leak of it says as little as it can about the player (T17).

> **DATA-3** `[Ledger]` The recorder MUST keep, of the telemetry and `Game.log`, only the fields the ledger's design (`docs/ledger.md`) names, each for a feature that uses it.

> **DATA-4** `[Ledger]` The recorder MUST NOT keep the player's handle, their account or character IDs, a server's or shard's address, or another player's name.

## The App's Log

The log holds what happened, by kind, count and duration, and no values, so that it can be shared to ask for help (T16).

> **DATA-5** `[Ledger]` The app's log MUST NOT hold a value from the telemetry, `Game.log` or the ledger: no amount, balance, name, ID, address or location, and no frame or line, whole or in part.

> **DATA-6** `[Ledger]` An exception that may carry input MUST be logged by its type and the method that raised it, never by its message, its data or a stack trace with file paths.

> **DATA-7** `[Ledger]` A test MUST feed made-up telemetry and `Game.log` lines carrying marker values through the parsers and the recorder, and fail if any marker appears in the log.

## The Ledger's Integrity

The raw events are the ledger's truth, and every report is derived from them (`docs/brief.md` "The Ledger"), so they survive a crash and are never changed (T3, T18).

> **DATA-8** `[Ledger]` The recorder MUST write an entry through to the disk before it treats the entry as recorded.

> **DATA-9** `[Ledger]` Loading the ledger MUST set aside a torn or unreadable record, keep every other record, and log how many it set aside.

> **DATA-10** `[Ledger]` A raw event MUST NOT be changed or removed once written; a label or a correction is a later record.

> **DATA-11** `[Ledger]` At most one instance of the app MUST write the ledger at a time.

> **DATA-12** `[Ledger]` Each raw event MUST name the game version it came from.

## What Leaves the PC

Nothing leaves the PC in `[Ledger]`. These are written in full when their phase is planned.

> **DATA-13** `[Voice]` What goes to a cloud service MUST be only the fields an allow-list in the code names (T26).

> **DATA-14** `[Voice]` The app MUST capture and send the player's voice only while the push-to-talk button is held (T28).

> **DATA-15** `[Voice]` An API key MUST be kept by Windows (the Credential Manager), never in a file, the settings, the log or the repo (T24, T27).

> **DATA-16** `[Public]` The app MUST send nothing about its player to anyone but the services the player set up: no crash reports, analytics or update checks that carry their data (T32).
