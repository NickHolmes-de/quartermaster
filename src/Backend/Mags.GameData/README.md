# Mags.GameData

The game's data, read from the player's own `Data.p4k`: the archive, CryXmlB, the DataForge database, the object containers, and the extraction of the places, ships, items, blueprints, contracts and mining (`docs/universe-store.md` "How the Extraction Writes It"). It ships in the executable for `game-data update`, and runs only in a command's process, never in the background app (`docs/locations.md` "The Store"). It reads only the archive's open entries (GAME-18, `docs/game-data.md` "What Is Not There"). How the extraction works is `docs/universe-store.md` "How the Extraction Writes It" and `docs/locations.md` "The Extraction", its layering `docs/locations.md` "The Code", and what the archive holds that it does not read yet `docs/game-data.md`.

## Entry Points

- `Archive/P4kArchive`: the archive's directory and entries.
- `Archive/CryXml`: CryXmlB into XML.
- `DataForge/DataForgeDatabase`: the DataForge database.
- `Extraction/GameDataExtraction`: builds everything the universe's file holds, in one pass over the archive.
- `Extraction/PlacesExtraction`: builds the store of places.

## Folders

- `Archive/`, `DataForge/`: the formats.
- `Extraction/`: the places, from the build manifest, `global.ini` and the object containers, and the other tables from the DataForge database (`ShipsExtraction`, `ItemsExtraction`, `BlueprintsExtraction`, `ContractsExtraction`, `MiningExtraction`).

## Dependencies

- **References**: `Mags.Places`, for the store it writes.
- **Must not reference**: the ledger, voice or the game's sources. The background app's code never calls it.

## Tests

`tests/Mags.Tests/GameData/`. The tests build made-up archives and databases, so that nothing from the game's files is committed.
