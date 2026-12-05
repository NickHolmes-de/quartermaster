# The Universe's Store

The part of the crew member's store (`docs/crew-member-store.md`) that holds the game's own data: the `universe` schema, kept as one database file for each channel, which the extraction builds from the player's own `Data.p4k` once per patch and the app reads whole into memory (ADR 0026, ADR 0018).

This is the design of #474. #476 has the extraction write the file, with the places in it, and #477 has the app read it in place of the places' JSON store (`docs/locations.md` "The Store"), which is what the app reads until then. The tables of ships, items, blueprints, contracts and mining are #475's design, in a section of their own here. UEX's prices and shops are a second file (ADR 0023), outside the milestone The Universe.

## The Universe's File

### The File

- **One file per channel**: `%LOCALAPPDATA%\Quartermaster\universe\<CHANNEL>.db`, since LIVE and PTU differ. The channel is upper case, as the JSON store's is. `docs/app-files.md` "Where Its Files Live" gains it when #476 writes it.
- **A SQLite database** of the format SQLite writes by default, rollback journal and 4,096-byte pages, so that the copy in memory reads it as it is (`SqliteConnection.Deserialize`, which #477 gives the schema to deserialize into, since it takes only `main` today).
- **Never committed, never shipped**, and with no personal data: it holds only the game's data, as the JSON store does (ADR 0018). The tests build made-up files (DEV-7).
- **The JSON store goes** once the app reads the file (#477): `PlaceStoreFile`, its source-generated context and its tests are removed, and its `format` with them. From then, the update deletes the channel's `places\<CHANNEL>.json` once it has written the file, and the `places\` folder once it is empty, so that no stale store is left in the player's folder. Until then (#476) the command writes both, so that the app the developer plays with keeps its places between the two commits.

### Its Header

- **A table of its own, `header`**, with one row: `format` (an integer), `channel`, `branch` (`sc-alpha-4.10.0`), `version` (`4.10.201.48085`), `build` (`RequestedP4ChangeNum`, the number `Game.log` names), and `built_at` (UTC, ISO 8601). It is the file's, not the store's: it is defined beside the file's code rather than in `StoreTables`, never copied into the `universe` database, and no view reads it.
- **The format** starts at 1, and rises with every change to the file's tables or columns, the tables of #478 to #482 each included. So a file an older app wrote, or one an older update left, is refused, and the tray asks for the update once.
- **Read first and alone**: on a connection with `trusted_schema` off, `sqlite_schema` must say `header` is a table, and then `SELECT format FROM header` runs, before any other table is read. So a view or trigger a file holds never runs, the header's included; every other table the app reads is checked the same way. Another format is refused, as the JSON store's is: the log says the file's format and the app's, and the tray says "Places: update needed" (`docs/locations.md` "Knowing When to Update").
- **Refused too**, and counted as no file, so that the views hold no place: a file that is not SQLite, one without the header, with a header that is no table or with no row in it, one that fails `PRAGMA quick_check`, and one whose tables lack a column the app reads. The log names SQLite's extended error code alone, so that nothing of the file's content reaches it.
- **The one check of staleness** is the header's build against the build `Game.log` named, false while that is not known, as `PlaceStoreFile.Stale` is today. `places status` and `PlacesStatus` both use it. `places status` takes only the reader's first step, the header and its format, and reads no other table.

### How the Extraction Writes It

- **The command** runs the extraction as today, and writes the file with SQLite from its own process. `sqlite3.dll` is beside the executable (ADR 0031), and the command loads it through `SqliteLibrary` as the app does. A DLL that is missing or fails its check ends the command with its one line and exit 1, and the file stays as it was.
- **Through a temporary file**: `universe\<CHANNEL>.db.<random>.tmp`, opened new, with `journal_mode = OFF` (a failure deletes the whole file, so no journal is needed) and `synchronous = FULL`. The header and every table are written in one transaction, the connection is closed, and the file is moved over the old one. A crash leaves the old file or the new, never half of either, and the app's watcher, which watches `*.db`, never sees the temporary file. A temporary file a killed command left behind is deleted by the next update before it writes, so that none piles up.
- **The tables are created from the app's own definitions**: each table of the `universe` schema in `StoreTables`, by its `Create` statement, so that the file and the database in memory can't drift apart.
- **The name**: #486 asks whether `places update` and `places status` become `game-data update` and `game-data status`, with the tray's "Update places" and its notes, now that the file holds more than the places. The recommendation is `game-data`, and #476 renames the command, #477 the tray's words, once it is decided. Until then, every name here is today's.
- **Its line, exit codes and folder** stay as `docs/locations.md` "The Command" gives them, with "the file" for "the store".

### The Places in It

The file holds the places' tables the crew member's store holds today (`docs/crew-member-store.md` "The Tables", `PlacesAdapter`), written by the command from the extraction instead of by the app from the JSON store, and with what `PlaceIndex` needs to be built again from them:

| Table | Columns | Read by |
|---|---|---|
| `places` | `number` (a key, in the extraction's order), `record` (the place's key, `StarMapObject.RR_MIC_LEO`), `name`, `kind` (its word, `station`), `on_place` (its parent's number), `body`, `system`, `shown` (`yes` or `no`, whether the starmap shows it), `description` (as the view sends it: each sentence holding a digit left out, null when nothing is left) | the `places` view, which reads only the columns it reads today; `PlaceIndex` |
| `place_services` | `place`, `service` (the app's keys only; an amenity the table lacks is counted in the command's line and not written) | the `places` view; `PlaceIndex` |
| `place_positions` | `place`, `x`, `y`, `z` (metres), for the places that have one | `PlaceIndex` only, no view |
| `place_entities` | `place`, `entity_name` (`OOC_Stanton_1b_Aberdeen`) | `PlaceIndex` only, no view |

- **New against today's tables**: `places` gains `record` and `shown`, `place_positions` loses `record` (it is in `places`), and `place_entities` is added. The views and the allow-list don't change, since neither reads a new column (`docs/crew-member-query.md` "The Views").
- **One mapping each way**, in the executable's `App`, as `PlacesAdapter` is today: from a `PlaceStore` to the tables' rows (numbers, bodies and systems through a `PlaceIndex`, and the description as `PlacesAdapter.Description` cleans it), which the command writes into the file and `measure-llm`'s made-up store writes into memory; and from the tables back to a `PlaceStore`, which builds the `PlaceIndex`. A place written and read back is the place, but for what the file leaves out on purpose: a service the app doesn't know, a parent the store lacks, and a description's sentences that hold a digit. No code uses them.
- **The projects keep their layers** (`docs/app-wiring.md` "The Projects"):
  - `Quartermaster.Places` keeps its records, `PlaceIndex` and the services' keys, and still references only `Quartermaster.Core`. It loses `PlaceStoreFile`, and `PlaceStore` loses `Format`, since the format is the file's. `PlaceStore` keeps the build's fields, which the extraction fills and the header is written from and read back into.
  - `Quartermaster.GameData` still gives the extraction's records (`PlacesResult`) and holds no SQLite, so that the archive code and the database code stay apart.
  - The file's code is in the executable's `App`, which references the places' records, `StoreTables` (through `Quartermaster.Voice`) and SQLite (through it too): the path and the paths (LIVE's first, then by channel, as `PlaceStoreFile.Paths` gives them), the header and its check, the write, and the read.

### How the App Reads It

- **Read as ADR 0026 has it**: the file's bytes are read whole, shared for read, write and delete, so that an update can replace the file while it is read, and the file is left closed. `sqlite3_deserialize` gives a connection a database of its own, which another connection can't attach by name. So the bytes are deserialized into a database attached to the `universe` writer's connection for the load, read, copied into the `universe` database the queries attach, and detached, which frees them.
- **In order**, on the dispatcher, where the JSON store is read today:
  1. the header, checked as a table, and its format, then `PRAGMA quick_check`, each refusing as "Its Header" says
  2. the places' tables, into a `PlaceStore` and its `PlaceIndex`
  3. each table of the `universe` schema in `StoreTables` copied by its named columns (`INSERT INTO main.t (…) SELECT … FROM file.t`) in one write transaction, as `CrewStore.Write` replaces a schema's tables, so that a query sees the old places or the new, never between.
  A file's table is read only if `sqlite_schema` says it is a table, with `trusted_schema` off, so that a view or trigger a file holds never runs, and only the app's own definitions are ever in the `universe` database.
- **Read again** when the file's last-write time changes, at a game start, and when the last read failed, as the JSON store is (`docs/locations.md` "The Store"). A refused file empties the places' tables and gives no index, as a refused store does now.
- **One reader for every process**: the same read, on a connection of its own opened in memory, gives `places status` the header alone (its first step), and `quartermaster report` and `voice lexicon-gaps` each channel's places, then closes. A file that can't be read, or no SQLite, leaves the stops named as the ledger keeps them, as a store that can't be read does today.
- **`PlacesStatus`** keeps its state and its notes (`PlacesState`), from the header. `charts_dated` reads it as today.
- **`distance_km`** takes the positions from the `PlaceIndex`, built from the same file in the same read, and `PlaceFunctions`' own connection on the `universe` database goes, since it read the same positions a second way.
- **`StoreFill`** no longer writes the places: the load is the write. `history` is still built again when the places change, since the stops' names and keys come from them.

### The Stops' Names and the Report

They read the places as today (`docs/locations.md` "Stops Named by the Store"), through a `PlaceIndex` built from the file:

- **The background app**: the index of the game's channel's file, as loaded above.
- **The report** and `voice lexicon-gaps`: every channel's file, LIVE's first and then by channel, each read once and closed. The ledger holds every channel's play, so a stop is named by the first file that knows it, as by the first store today.

### Its Memory

- **The places alone**: the JSON store is about 0.47 MB on LIVE 4.10, and the file should be about that. #476 measures it.
- **Held once while the app runs**: the `universe` database in memory, at about the file's size, beside the `PlaceIndex`'s objects, which the app holds today. That is within ADR 0026's "a few megabytes", which #475 keeps the whole universe to.
- **For a moment at each load**, about three times the file's size: the bytes read, SQLite's copy of them, and the database in memory. A load while the app runs, after an update, holds the old tables too until the copy commits, about four times. All but the new tables are freed once the copy is done.
- **What `measure.ps1` sees**: the file is loaded as the app starts (ADR 0030), so the working set it samples holds it. The script doesn't change. #477 runs it before and after, and records the change in `docs/app-measuring.md`, as the crew member's store's was. The app logs one line at each load: the channel, the file's size in KB and the load's time in milliseconds, with no place, so that a file that grows shows in the log.

### The Tests

- **Made-up files only** (DEV-7): a made-up `PlaceStore` written by the file's own write into a temporary folder, and read back.
- **They check**: a place's round trip, a parent, a position, the services and the entity names among it; the header's fields; and each refusal of "Its Header", with another format, no header, a header that is a view, a file that is not SQLite, a table that lacks a column, and a view in place of a table.
- **The app's load** is tested over a made-up file in the store in memory: the `places` view reads the same rows as from `PlacesAdapter` today, and a file replaced while the app runs is read again.
