# Keep the Ledger as an Append-Only File of JSON Lines

## Status

Folded into docs/ledger.md "The File", 2026-12-10.

## Context

The ledger keeps the raw events of play, append-only, and every report is derived from them, so that a better attribution rule can recompute the whole history (`docs/brief.md` "The Ledger"). How the events are kept on disk shapes the recorder, the reports and the build, which must stay NativeAOT-clean with no reflection (`CLAUDE.md` "Ground Rules").

The question was #2. The developer decided in their answer on #2, as it recommended.

## Decision

**The ledger is one append-only file of JSON lines, written and read with source-generated `System.Text.Json`, and loaded whole to derive the reports.**

- **One record a line**, each a JSON object. The records and how their format changes are `docs/ledger.md`.
- **Source-generated serialisation**, with no reflection, so that the build stays AOT-clean.
- **Loaded whole**: a session adds a few hundred records, with fuel kept at stops and refills rather than at every change, so years of play load in well under a second. The reports are computed in code from what is loaded.
- **A torn last line** after a crash is detected and set aside (DATA-9), and every other record is kept.
- **SQLite is reconsidered only if loading ever takes noticeable time.**

## Alternatives

- **SQLite, through `Microsoft.Data.Sqlite`.** Not chosen: it gives queries without loading everything, and transactions, but it adds a package and a native library to keep AOT-clean, and a binary file the player can't read. At a few hundred records a session the queries it offers are not needed.

## Consequences

- No package and no native library: the file is written with what .NET already has.
- The player can read their ledger in any editor.
- The file is only appended to and read, never rewritten (DATA-10), so a label or a correction is a later record of its own.
- Fuel is kept at stops and refills, not at every change of the reading, so that the file stays small enough to load whole.
- The background app and the console commands share the file, one at a time (`docs/app.md` "The Ledger's File").
- Every report reads the whole history at each run. If that ever takes noticeable time, a new ADR decides what replaces it.
