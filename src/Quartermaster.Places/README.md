# Quartermaster.Places

The store of places and its queries, which the background app reads at run time: its records, its file with source-generated JSON, finding a place by name, and the nearest place with a service. It holds no archive code, so that what runs all day reads only the store (ADR 0018). What it answers is `docs/locations.md` "The Store" and "Answering From the Store".

## Entry Points

- `PlaceStoreFile`: reads and writes a channel's store.
- `PlaceStore`: the loaded store and its queries, with `PlaceIndex` and `PlaceNames` for finding a place by name.
- `Place` and `Services`: the records.

## Folders

None: its files sit at its root.

## Dependencies

- **References**: `Quartermaster.Core`.
- **Must not reference**: `Quartermaster.GameData`, which references it to write the store (ADR 0018).

## Tests

`tests/Quartermaster.Tests/Places/`.
