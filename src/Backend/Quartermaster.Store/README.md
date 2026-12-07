# Quartermaster.Store

The crew member's store: so far SQLite's bindings over the pinned `sqlite3.dll` (ADR 0031) and the guarded read-only connection the LLM's queries run on (ADR 0025, ADR 0032). It keeps the native engine out of the other layers. What the store holds and how a query is guarded is `docs/crew-member-store.md` "The Store and Its Queries".

## Entry Points

- `Sqlite/SqliteLibrary`: the pinned version and loading the DLL.
- `Sqlite/SqliteConnection` and `Sqlite/SqliteStatement`: a connection and its statements.
- `Queries/QueryConnection`: the read-only connection behind the authorizer, the limits and the time bound.

## Folders

- `Sqlite/`: the bindings, source-generated `LibraryImport` (`SqliteMethods`).
- `Queries/`: the guarded connection.

## Dependencies

- **References**: `Quartermaster.Core`. Building it needs the DLL in `artifacts/tools/`, which `scripts/get-sqlite.ps1` fetches.
- **Must not reference**: any other project of the app's. Only `Quartermaster.Voice` has a project reference to it; the executable uses its types through that one.

## Tests

`tests/Quartermaster.Tests/Store/`.
