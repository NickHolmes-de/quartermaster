# Run SQLite as sqlite.org's Pinned DLL Through LibraryImport

## Status

Accepted, 2026-12-03.

## Context

The crew member's store is SQLite tables that the LLM queries in SQL on a read-only connection (proposed ADRs 0025 to 0028, from #367). .NET has no SQL engine of its own, so the app needs a new native library or a new package, which is the developer's decision. The engine is what makes a query safe by construction (no writes, no file or network, a time limit), and it must stay NativeAOT-clean (`CLAUDE.md` "Ground Rules").

The question was #380. The developer decided in their answer on #380, as it recommended.

**The build was checked** before this was written: sqlite.org's prebuilt `sqlite-dll-win-x64-3540100.zip` (SQLite 3.54.1), whose SHA3-256 matched the one sqlite.org publishes, loaded from a throwaway script outside the repo.

- **It exports every function the design calls**: open, prepare, step, the columns, finalize, close, `sqlite3_set_authorizer`, `sqlite3_progress_handler`, `sqlite3_limit`, `sqlite3_db_config`, `sqlite3_create_function_v2`, `sqlite3_deserialize`, `sqlite3_interrupt`, and the column metadata (`sqlite3_column_table_name`, `sqlite3_column_origin_name`, `sqlite3_column_database_name`).
- **Its compile options** include `ENABLE_COLUMN_METADATA`, `ENABLE_MATH_FUNCTIONS`, `ENABLE_PERCENTILE`, `THREADSAFE=1` and `TEMP_STORE=1` (temporary storage in a file unless a connection says otherwise).
- **Two connections share one `memdb` database**: one opened to write created a table and a view, and one opened read-only read the view and was refused a write ("attempt to write a readonly database").
- **The column metadata of a column read through a view names its base table**, not the view: `SELECT a FROM v`, where `v` selects `a` from `t`, gives `t`.
- **The build has eponymous virtual tables** that a query can name without creating them: `sqlite_dbpage`, `dbstat`, `bytecode`, `sqlite_stmt` and `carray`.

## Decision

**The app runs SQLite as sqlite.org's own prebuilt `sqlite3.dll` for Windows x64, pinned by version and SHA-256, published beside the executable, and called through source-generated `LibraryImport` with no package.**

- **The DLL is sqlite.org's**, from its `sqlite-dll-win-x64` zip, public domain. The first pin is 3.54.1: the zip's SHA-256 `f436f53ad8f965af43f3817b42c99c0689e6787f6b7ace208fe38dab7ffc4971`, and `sqlite3.dll`'s (3.4 MB) `4b59d3cded9dc1608544160f3b4b10ac974c6ac0d6ffc23064e5f4c8dbd05aea`.
- **Pinned and checked** (DEV-13): both hashes are named in the code. `scripts/publish.ps1` downloads the zip into `artifacts/tools/`, checks it, and copies the DLL beside the executable, as it does `whisper.cpp`'s (ADR 0013). The app checks the DLL before it first loads it.
- **The binding is the app's own**: the C functions it calls are declared with source-generated `LibraryImport`, which is AOT-clean, and no more of SQLite's API than the store and its guards need.
- **The app's aggregates** (`pooled_rate`, and any other measure the ledger defines) are registered with `sqlite3_create_function_v2`, and SQLite calls them back through `[UnmanagedCallersOnly]` function pointers, with no reflection.
- **Loaded as the app starts**, as voice is (ADR 0030), and by the extraction command that builds the universe's file.
- **A new version** is pinned by a commit of its own, which checks the exports and compile options above again.

## Alternatives

- **`Microsoft.Data.Sqlite`, with `SQLitePCLRaw`'s bundled native library.** Not chosen: less code of the app's own, but two packages and their native library, an ADO.NET layer the app doesn't need, and the authorizer and progress handler reached only through `SQLitePCLRaw`'s raw API. Its NativeAOT support would have to be proved with no warning, as ADR 0012 found the Anthropic SDK fail it.
- **SQLite compiled from its amalgamation and linked into the executable** (`NativeLibrary` and `DirectPInvoke`). Not chosen: the app would stay one file, but the build would compile C, a new build step, which ADR 0013 turned down for `whisper.cpp`.
- **A query language of the app's own**, as JSON the LLM fills, interpreted in C#. Not chosen: nothing new to ship, but an interpreter to build and keep, joins hard to express, and a language the model has never seen (ADR 0025 "Alternatives").

## Consequences

- No package is added. The app ships one more DLL beside the executable, about 3.4 MB, and `docs/app.md` names it when it is built.
- The binding is code of the app's own to write and test: each call, each error code, and the callbacks.
- **A plain column's kind is found through its base table's column**, since that is what the column metadata gives. A view's computed column has no origin. ADR 0025's rule that a plain column takes its view's kind has to say so before it is accepted.
- **`median()` and `percentile()` are SQLite's own** in this build, so only the measures the ledger defines itself (`pooled_rate`) need to be the app's. A new pin has to keep `ENABLE_PERCENTILE`, or the app registers its own.
- **The authorizer refuses the eponymous virtual tables** (`sqlite_dbpage`, `dbstat`, `bytecode`, `sqlite_stmt`, `carray`), since `sqlite_dbpage` reads a database's raw pages past every view. DATA-17's hostile queries name them.
- **Temporary storage is set to memory** on every connection, since this build's default is a file.
- SQLite is public domain, so it can be shipped with the app if it is ever published.
