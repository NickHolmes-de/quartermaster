# Mags.Places

The store of places and its queries, which the background app reads at run time: its records, finding a place by name, and the nearest place with a service. It holds no archive code and no SQLite, so that what runs all day reads only the store (`docs/locations.md` "The Store"). The universe's file it is read from is the executable's (`UniverseFile`, `docs/universe-store.md` "The Places in It"). What it answers is `docs/locations.md` "The Store" and "Answering From the Store".

## Entry Points

- `PlaceStore`: a channel's places and the build they came from, with `PlaceNames` for finding a place by name.
- `PlaceIndex`: the queries, each with its section of `docs/locations.md` "Answering From the Store": finding a place by name (`Find`) or by its exact name alone (`Named`), a place's description, the place an entity name stands for, where the player is (`PlayerAt`), the nearest with a service, one place as seen from another (`Between`), a place with every place under it (`Within`), and the places the starmap shows under one (`Under`).
- `Place` and `Services`: the records.

## Folders

None: its files sit at its root.

## Dependencies

- **References**: `Mags.Core`.
- **Must not reference**: `Mags.GameData`, which references it for the records it extracts (`docs/locations.md` "The Store").

## Tests

`tests/Mags.Tests/Places/`.
