# Mags.Places

The store of places and its queries, which the background app reads at run time: its records, finding a place by name, and the nearest place with a service. It holds no archive code and no SQLite, so that what runs all day reads only the store (`docs/locations.md` "The Store"). The universe's file it is read from is the executable's (`UniverseFile`, `docs/universe-store.md` "The Places in It"). What it answers is `docs/locations.md` "The Store" and "Answering From the Store".

## Entry Points

- `PlaceStore`: a channel's places and the build they came from, with `PlaceIndex` and `PlaceNames` for finding a place by name.
- `Place` and `Services`: the records.

## Folders

None: its files sit at its root.

## Dependencies

- **References**: `Mags.Core`.
- **Must not reference**: `Mags.GameData`, which references it for the records it extracts (`docs/locations.md` "The Store").

## Tests

`tests/Mags.Tests/Places/`.
