# The Universe's Store

The part of the crew member's store (`docs/crew-member-store.md`) that holds the game's own data: the `universe` schema, kept as one database file for each channel, which the extraction builds from the player's own `Data.p4k` once per patch and the app reads whole into memory (`docs/crew-member-store.md` "The Tables", `docs/locations.md` "The Store"). A database file, not JSON, since the universe is about ten times the places' data, which would be parsed and inserted at each load of a store that doesn't change between patches; a database file is read into memory as it is.

The extraction writes the file, with the places, the ships, the items, the blueprints, the contracts and the mining in it, and the app reads its places from it (`docs/locations.md` "The Store") and copies every table into memory. The rest is a design: #483 and #484 add the views over the tables (`docs/crew-member-query.md` "The Views"). UEX's prices and shops are a second file (`docs/security/cloud-services.md` "The Price Download"), outside the milestone The Universe.

## The Universe's File

### The File

- **One file per channel**: `%LOCALAPPDATA%\Mags\universe\<CHANNEL>.db`, since LIVE and PTU differ. The channel is upper case (`docs/app-files.md` "Where Its Files Live").
- **A SQLite database** of the format SQLite writes by default, rollback journal and 4,096-byte pages, so that the copy in memory reads it as it is (`SqliteConnection.Deserialize`, given the schema to deserialize into).
- **Never committed, never shipped**, and with no personal data: it holds only the game's data (`docs/brief.md` "Decided"). The tests build made-up files (DEV-7).
- **No JSON store is left**: the update deletes the channel's `places\<CHANNEL>.json`, the store the app read before the file, once it has written the file, and the `places\` folder once it is empty, so that no stale store is left in the player's folder.

### Its Header

- **A table of its own, `header`**, with one row: `format` (an integer), `channel`, `branch` (`sc-alpha-4.10.0`), `version` (`4.10.201.48085`), `build` (`RequestedP4ChangeNum`, the number `Game.log` names), and `built_at` (UTC, ISO 8601). It is the file's, not the store's: it is defined beside the file's code rather than in `StoreTables`, never copied into the `universe` database, and no view reads it.
- **The format** is 7, with the contracts' `reputation_outcome`, and rises with every change to the file's tables or columns. So a file an older app wrote, or one an older update left, is refused, and the tray asks for the update once.
- **Read first and alone**: on a connection with `trusted_schema` off, `sqlite_schema` must say `header` is a table, and then `SELECT format FROM header` runs, before any other table is read. So a view or trigger a file holds never runs, the header's included; every other table the app reads is checked the same way. Another format is refused: the log says the file's format and the app's, and the tray says "Game data: update needed" (`docs/locations.md` "Knowing When to Update").
- **Refused too**, and counted as no file, so that the views hold no place: a file that is not SQLite, one without the header, with a header that is no table or with no row in it or more than one, one that fails `PRAGMA quick_check`, and one whose tables lack a column the app reads. The log names SQLite's extended error code alone, so that nothing of the file's content reaches it.
- **The one check of staleness** is the header's build against the build `Game.log` named, false while that is not known: `UniverseFile.Stale`, which `game-data status` and `PlacesStatus` both use. `game-data status` takes only the reader's first step, the header and its format, and reads no other table.
- **The code** is `UniverseFile` in the executable's `App`: `Header` and `Places` read a file on a connection given the schema it is in, so that the app's load (`Load`) and every other reader use the same read, and `ReadHeader` and `Read` read a file's bytes into a database in memory of their own first. Every refusal is an `InvalidDataException`.

### How the Extraction Writes It

- **The command** runs the extraction, `GameDataExtraction` in `Mags.GameData`'s `Extraction/`: one pass over the archive's directory, the DataForge database and `global.ini` read once, then the places (`PlacesExtraction`), the ships (`ShipsExtraction`), the blueprints (`BlueprintsExtraction`), the items (`ItemsExtraction`), the contracts (`ContractsExtraction`) and the mining (`MiningExtraction`) built from them, into a `GameDataResult`. The ships and the items read each item's record once, through one `ItemReader`, and the ships' stock loadouts and the blueprints give the items which records they hold and make. The places give the contracts and the mining the places' keys, so that an area or a provider's place is only a place the file has, and the places' walk gives the mining the place each provider is tied to. The blueprints, the contracts and the mining read their records through one `RecordWalk` each, which counts what is left out by the rules of "The Rules for Every Table". It writes the file with SQLite from its own process. `sqlite3.dll` is beside the executable (ADR 0031), and the command loads it through `SqliteLibrary` as the app does. A DLL that is missing or fails its check ends the command with its one line and exit 1, and the file stays as it was.
- **Through a temporary file**: `universe\<CHANNEL>.db.<random>.tmp`, opened new, with `journal_mode = OFF` (a failure deletes the whole file, so no journal is needed) and `synchronous = FULL`. The header and every table are written in one transaction, the connection is closed, and the file is moved over the old one. A crash leaves the old file or the new, never half of either, and the app's watcher, which watches `*.db`, never sees the temporary file. A temporary file a killed command left behind is deleted by the next update before it writes, so that none piles up.
- **The tables are created from the app's own definitions**: each table of the `universe` schema in `StoreTables`, by its `Create` statement, so that the file and the database in memory can't drift apart.
- **The name**: `game-data update` and `game-data status` (`GameDataCommand`), so that the name says what the command reads and builds now that the file holds more than the places (decided on #486). No alias for the old `places` is kept, since Phase 1 is the developer's own use. The tray's "Update game data" launches it through the command's constant, and its notes are "Game data: not built yet", "Game data: update after the patch" and "Game data: update needed". The folder, the schema and the code stay `universe`, which the player seldom sees.
- **Its line, exit codes and folder** are as `docs/locations.md` "The Command" gives them. The line also gives the ships, items, blueprints and contracts written and what "The Rules for Every Table" counts: `Wrote 1974 places, 314 ships, 11344 items, 1633 blueprints and 2260 contracts from LIVE, … ; 7 ship names whose records disagree, 62 loadout entries naming no record, 392 encrypted loadouts left out, 3 blueprint references naming no record, 1 contract reference naming no record, 16 contract places the places lack`, each count only when it is not 0.

### The Places in It

The file holds the places' tables the crew member's store holds (`docs/crew-member-store.md` "The Tables", `PlacesAdapter`), with what `PlaceIndex` needs to be built again from them. The command writes them into the file from the extraction, and the app copies them into memory as it loads the file:

| Table | Columns | Read by |
|---|---|---|
| `places` | `number` (a key, in the extraction's order), `record` (the place's key, `StarMapObject.RR_MIC_LEO`), `name`, `kind` (its word, `station`), `on_place` (its parent's number), `body`, `system`, `shown` (`yes` or `no`, whether the starmap shows it), `description` (as the view sends it: each sentence holding a digit left out, null when nothing is left) | the `places` view, which reads only the columns it reads today; `PlaceIndex` |
| `place_services` | `place`, `service` (the app's keys only; an amenity the table lacks is counted in the command's line and not written) | the `places` view; `PlaceIndex` |
| `place_positions` | `place`, `x`, `y`, `z` (metres), for the places that have one | `PlaceIndex` only, no view |
| `place_entities` | `place`, `entity_name` (`OOC_Stanton_1b_Aberdeen`) | `PlaceIndex` only, no view |

- **The places' own key is in `places` alone**: `record`. The views and the allow-list read none of `record`, `shown` or `place_entities` (`docs/crew-member-query.md` "The Views").
- **One mapping each way**, `PlacesAdapter` in the executable's `App`: `Rows`, from a `PlaceStore` to the tables' rows (numbers, bodies and systems through a `PlaceIndex`, and the description as `PlacesAdapter.Description` cleans it), which the command writes into the file and `measure-llm`'s made-up store into memory; and `Store`, from the tables and the header back to a `PlaceStore`, which builds the `PlaceIndex`. A place written and read back is the place, but for what the file leaves out on purpose: a service the app doesn't know, a parent the store lacks, and a description's sentences that hold a digit. No code uses them.
- **The projects keep their layers** (`docs/app-wiring.md` "The Projects"):
  - `Mags.Places` keeps its records, `PlaceIndex` and the services' keys, and still references only `Mags.Core`. It holds no file of its own, and `PlaceStore` no format, since the format is the file's. `PlaceStore` holds the build's fields, which the extraction fills and the header is written from and read back into.
  - `Mags.GameData` gives the extraction's records (`GameDataResult`, with `PlacesResult`, `ShipsResult`, `ItemsResult`, `BlueprintsResult` and `ContractsResult`) and holds no SQLite, so that the archive code and the database code stay apart.
  - The file's code is `UniverseFile` in the executable's `App`, which references the places' records, `StoreTables` (through `Mags.Voice`) and SQLite (through it too): the path and the paths (LIVE's first, then by channel), the header and its check, the write, and the read. `ShipsAdapter`, `ItemsAdapter`, `BlueprintsAdapter` and `ContractsAdapter` beside it map the extraction's ships, items, blueprints and contracts to their tables for the write; nothing maps them back, since the app only copies the file's tables.
- **A read of the places reads only the places' tables** (`PlacesAdapter.Tables`), so that the report and `voice lexicon-gaps` read none of the ships.

### How the App Reads It

- **Read whole and left closed**: the file's bytes are read whole, shared for read, write and delete, and the file is left closed, so that an update can replace it even while it is read, no handle of the app's stops an update or the daily download from replacing it, and a query never reads a file half written. Opened in place, read-only, it would save its size in memory, but on Windows an open file can't be replaced while the app runs. `sqlite3_deserialize` gives a connection a database of its own, which another connection can't attach by name. So the bytes are deserialized into a database attached to the `universe` writer's connection for the load, read, copied into the `universe` database the queries attach, and detached, which frees them.
- **In order**, on the dispatcher (`PlacesStatus`, through `CrewStore.LoadUniverse` and `UniverseFile.Load`):
  1. the header, checked as a table, and its format, then `PRAGMA quick_check`, each refusing as "Its Header" says
  2. the places' tables, into a `PlaceStore` and its `PlaceIndex`
  3. each table of the `universe` schema in `StoreTables`, checked as a table with every column the copy reads, then copied by its named columns (`INSERT INTO main.t (…) SELECT … FROM file.t`) in one write transaction, as `CrewStore.Write` replaces a schema's tables, so that a query sees the old places or the new, never between.
  A file's table is read only if `sqlite_schema` says it is a table, with `trusted_schema` off, so that a view or trigger a file holds never runs, and only the app's own definitions are ever in the `universe` database.
- **The store is opened first**: the app opens the crew member's store as it starts, then loads the file into it, then builds `history`. Without the store, as when SQLite fails to open it, the file is read on a connection of its own, so that the stops are still named; without SQLite at all, no file is read.
- **Read again** when the file's last-write time changes, at a game start, and when the last read failed (`docs/locations.md` "The Store"). A refused file, or none, empties the places' tables and gives no index.
- **One reader for every process**: the same read, on a connection of its own opened in memory, gives `game-data status` the header alone (its first step), and `mags report` and `voice lexicon-gaps` each channel's places, then closes. A file that can't be read, or no SQLite, leaves the stops named as the ledger keeps them.
- **`PlacesStatus`** keeps its state and its notes (`PlacesState`), from the header. `charts_dated` reads it.
- **`distance_km`** takes the positions from the `PlaceIndex`, built from the same file in the same read, so that `PlaceFunctions` holds no connection of its own.
- **`StoreFill`** never writes the places: the load is the write. `history` is still built again when the places change, since the stops' names and keys come from them.

### The Stops' Names and the Report

They read the places (`docs/locations.md` "Stops Named by the Store") through a `PlaceIndex` built from the file:

- **The background app**: the index of the game's channel's file, as loaded above.
- **The report** and `voice lexicon-gaps`: every channel's file, LIVE's first and then by channel, each read once and closed. The ledger holds every channel's play, so a stop is named by the first file that knows it.

### Its Memory

- **Its size**: on LIVE 4.10 the file is 3.51 MB (3,514,368 bytes). The places' tables are 0.34 MB of it (1,974 places), less than the 0.55 MB a JSON store of them takes. The ships' 314 rows and their loadouts' about 7,400 are 0.44 MB, more than the estimate's share, since a loadout row holds both classes as text. The items' 11,344 rows and the components' 676 are 1.07 MB, a little below the estimate. The blueprints' 1,633 rows, their 4,354 materials, the 207 resources and the 838 pool entries are 0.60 MB, as estimated. The contracts' seven tables add 0.91 MB (905,216 bytes), above the estimate's 0.6 MB, since each of the 2,260 contracts holds its GUID and its keys as text: 2,260 contracts, 2,387 contract areas, 968 contract pools, 239 areas' places, 267 standings, 39 ladders and 39 factions. The mining's five tables add 0.10 MB (106,496 bytes): 25 providers' places, 351 providers' rocks, 249 rocks, 1,112 rocks' parts and 9 refining methods.
- **The command's time**: 0.9 to 1.2 s published. The ships, the items, the blueprints, the contracts and the mining add little, since they read only the database the places read already: the mining's records take about 3 ms. The places' walk reads each body's `pivot.entxml` beside the container it opens already, 31 files of 70 KB in all, in about 40 ms.
- **Held once while the app runs**: the `universe` database in memory, at about the file's size, beside the `PlaceIndex`'s objects. That is within the few megabytes estimated from the probes' measure (`docs/game-data.md` "A Measure of the Whole").
- **For a moment at each load**, about three times the file's size: the bytes read, SQLite's copy of them, and the database in memory. A load while the app runs, after an update, holds the old tables too until the copy commits, about four times. All but the new tables are freed once the copy is done.
- **What `measure.ps1` sees**: the file is loaded as the app starts (`docs/voice.md` "Loading Voice"), so the working set it samples holds it. The script doesn't change; its measure before and after the app read the file is in `docs/app-measuring.md`. The app logs one line at each load, `Loaded the game's data for LIVE: 332 KB in <t> ms`: the channel, the file's size in KB and the load's time in milliseconds, with no place, so that a file that grows shows in the log.

### The Tests

- **Made-up files only** (DEV-7): a made-up `PlaceStore` and made-up ships, items, blueprints, contracts and mining written by the file's own write into a temporary folder, and read back.
- **They check** (`UniverseFileTests`): a place's round trip, a parent, a position, the services and the entity names among it; the ships' rows, their sums and their loadouts', the items' rows and a component's stats alone in `components`, and their copy by the load, which refuses a file without them or with a column of them gone; the header's fields; and each refusal of "Its Header", with another format, a format that is no number, no header, a header with no row or two, a header that is a view, a position held twice, a file that is not SQLite, a missing table, a table that lacks a column, and a view in place of a table.
- **The app's load** is tested over a made-up file in the store in memory (`PlacesStatusTests`): the places' tables hold the rows `PlacesAdapter` gives for the same store, a file replaced while the app runs is read again, and a refused file empties them.
- **The ships' extraction** is tested over a made-up DataForge database laid out as the game's (`ShipsExtractionTests`, `TestShips`): a ship's names, kind and crew, its cargo grids' cells, its tanks, its ore hold, the stock record of a name, a nested loadout and an item's own, a loadout that names its own item, the copies left out, an entry naming no record and a loadout in a file counted, a reference to no record falling back to the class, a record lacking a field counted, and a name whose records disagree. `GameDataCommandTests` checks the command's line over a made-up archive holding ships, items, a blueprint in a pool, a contract and two mining providers, and `LlmToolsTests` and `StoreQueryToolTests` the rounding of each ending of "The Rules for Every Table" that #478 to #483 add.
- **The items' extraction** is tested over the same made-up database (`ItemsExtractionTests`): an item's name, type, size and maker; which items are kept (a shop's, a blueprint's, a stock loadout's) and which not (one with no name, one only another process makes); a component's grade; the class from a description's line; each component's stats, a power plant's, a shield's, a cooler's in either unit and a quantum drive's, from the `Online` state; a tank's capacity and no other item's; a ship's sums of its stock components, and none for a ship without them; an item it can't read, counted only where it would be kept, and left out of a ship that carries it; and a maker with no name.
- **The blueprints' extraction** is tested over the same made-up database (`BlueprintsExtractionTests`): a blueprint's item, time and each slot's material; a recipe with a choice of slots and its `pick_count`; an item cost; a slot without text taking its choice's name; a blueprint of another process or of no item left out, and one with no tier; a default blueprint; a resource's name, its refined version and its markup left out; a resource named only by markup having no name; a pool, and an entry naming no record counted; a default naming no record counted; a material naming no record, or none, left out and counted; and a cost it doesn't know failing its blueprint alone, counted once. `UniverseFileTests` checks the four tables' rows and their copy by the load.
- **The contracts' extraction** is tested over a made-up database of generators, factions, scopes and localities (`ContractsExtractionTests`, `TestContracts`): a career contract's faction, ladder, template and range of standings; its area as a locality's places by their keys, a place the places lack counted; a place a contract names alone as an area of itself; a title's token left out, and a title of only a token as none; a fixed reputation of its own faction and ladder among two, and one taken away below 0; none as 0 and a calculated one as not known; a list's contract, with no faction, taking its first reputation; a pool and its chance; a contract, or a handler, not for release left out; an introductory contract kept; the ladders' standings in order, and a placeholder's ladder left out with its references, and a contract on it given no ladder; a faction with no text; the references to no record and a generator it can't read counted; a handler's faction the database lacks taking no other faction's reputation; and a handler with no released contract giving no area and counting no place. A legacy contract is tested over made-up broker entries in the same database: its ID, name, title, kind, faction, ladder and area from its entry; a locality as its area, and a place the places lack counted; "at least" a standing through the last of its ladder, and "equal to" it as both; another comparison, two requirements or none giving no standings and counted, and a requirement it can't read taking no faction's reputation; a placeholder's ladder giving no ladder or standings; its handler's own availability giving no area; its reputation from the first list that holds one, and 0 with none; a requirement's faction the database lacks giving none and counted; one held back by itself, its entry or its handler left out; and one with no entry, an entry the database lacks or one it can't read left out and counted, the others kept. `GameDataCommandTests`' archive holds a legacy contract too. `UniverseFileTests` checks the seven tables' rows and their copy by the load.
- **The mining's extraction** is tested over a made-up database of providers, harvestables, rocks and refining methods (`MiningExtractionTests`, `TestMining`): a provider the walk tied to a place, and one tied to none, to a place the places lack or to no record, counted; a rock's share within each of its groups apart, a harvestable that is no rock in the sum, and two groups of one name as one; salvage and plants left out; two harvestables of one rock as one row; a rock's parts as fractions, an ore of two parts spanning both; a refining method's name and words; and a reference to no record counted. `PlacesExtractionTests` checks over a made-up archive that a provider a container's `pivot.entxml` names is tied to its `Child`'s place, one in a container too deep is not, and a `pivot.entxml` that is no XML ties none and keeps the places, and `UniverseFileTests` the five tables' rows and their copy by the load.

## The Tables

The tables of the game's own data beside the places, each a table of the `universe` schema in `StoreTables`, so that the file and the database in memory hold the same ("How the Extraction Writes It"). Where each fact is in the archive is `docs/game-data.md`; the views over the tables are `docs/crew-member-query.md` "The Views". #478 built the ships', #479 the items', #480 the blueprints', #481 the contracts' and #482 the mining's.

### The Rules for Every Table

- **The keys are the game's own** (`docs/crew-member-store.md` "The Tables"), as text of the kind `Word`, as `places.record` is: a ship's class (`ANVL_Asgard`, the record's name without its struct, as the stream and the purchase line give it), an item's, a blueprint's, a pool's, a resource's, a rock's, a faction's, a ladder's and a standing's record name, a contract's ID, and a place's record (`places.record`). A display name is a column, never a key. The views join on the keys and show none. A table's own key column is named for what it holds (`items.item`, `blueprints.blueprint`, `resources.resource`), as the columns that join to it are, so that a join reads `recipe_parts.blueprint = blueprints.blueprint`; `places.record` and `contracts.id` keep their names.
- **A name** is the `global.ini` text of its key, of the kind `Name`, null where the key has no text or only a placeholder.
- **In the tables below**, "key" is such a key, and "figure" a `Figure` whose unit its name's ending gives.
- **A figure has its unit in its name**, the same ending a computed column is rounded by (`QueryViews.Endings`), so that a figure a query works out from a column, such as a difference, is rounded as the column is. The endings the tables add, each a `StoreUnit` with its `Figures` method and its rounding in `StoreQueryTool`, added by the task that first writes one:

| Ending | What | Rounded to | Example | Added by |
|---|---|---|---|---|
| `scu` | SCU | at most two decimal places, without trailing zeros (`StoreUnit.Scu`, `Figures.Scu`), so that a recipe's 0.04 SCU is said | 180, 15.6, 0.04 | #478 |
| `size` | an item's size, a column named only `size` | a whole count | 2 | #479 |
| `points`, `points_per_second` | a shield's health and its regeneration | three significant figures, as aUEC is | 42,200; 8,020 | #479 |
| `km_per_second` | a quantum drive's speed | three significant figures | 238,000 | #479 |
| `seconds` | a shield's delays, a drive's spool and cooldown | one decimal place | 6.9 | #479 |
| `segments` | power | a whole count | 20 | #479 |
| `units` | a cooler's coolant, which may have a fraction (35.2) | three significant figures, as `points` | 46, 35 | #479 |
| `minutes` | a recipe's time | one decimal place | 8.0 | #480 |
| `quality` | a material's least quality, 0 to 1,000 | a whole count | 500 | #480 |
| `reputation` | reputation | a whole count, with its sign | 5800, -190500 | #481 |
| `times` | a ratio a query works out | one decimal place | 2.1 | #483 |

- **Nothing a view works out is text** (`docs/crew-member-query.md` "The Query"). So every `yes` or `no` a view shows is a table's column, and where a view would name one of two things it shows both columns, one of them null.
- **What is left out is counted**: a reference to a record the database lacks, a loadout in an encrypted file (GAME-18, `docs/game-data.md` "What Is Not There"), and a place the places' table lacks. The command's line gives each count and names none.

### Ships

Built by #478, with the sums of the components' stats by #479.

**Which records**: the vehicle records (those with `VehicleComponentParams`) whose name key has text and whose class holds none of the parts below between its underscores, compared without case (`ShipsExtraction.DroppedParts`). On LIVE 4.10 that keeps 314 of the 1,111, with 281 names. Event paints (`_BIS2950`, `_Fleetweek`), colours and the collector and executive editions (`_Collector_Military`, `_Exec_Stealth`) are kept, since a player may own one and the game sends its class. The rest are copies no player flies, so a class the game sends for one of them finds no ship, which is said as not known. The parts dropped:

- **AI crews**: `PU`, `AI` (`_PU_AI_CIV`, `_PU_AI_CRIM`, `_AI`).
- **Templates and unmanned copies**: `Template`, `Unmanned`.
- **Derelicts and wrecks**: `Derelict`, `Wreck`, `NoDebris`, `Lootable`.
- **Showroom displays**: `Display`.
- **Test, temporary and tutorial copies**: `Test`, `Temp`, `BMBRCK`, `Tutorial`, `Teach`.
- **The copies missions use**: `Boarded`, `Hijacked`, `Mission`, `Drug`, `Prison`, `NoCrimesAgainst`, `Tier`, `Indestructible`, `NoInterior`.
- **Records that are no ship**: `SalvageableDebris`, `EAObjectiveDestructable`, `Probe`, `Sentry`.

`ships`, one row for each:

| Column | Kind | What |
|---|---|---|
| `class` | key | The record's name, `ANVL_Asgard` |
| `ship` | Name | The class as the ledger speaks it (`SpokenText.ShipName`, "Asgard"), so that a view joins it to `now`'s and `runs`' `ship` exactly |
| `name` | Name | Its display name, "Anvil Asgard" |
| `stock` | Word | `yes` for the record a ship asked for by name stands for (`docs/crew-member-store.md` "The Tables"): of the kept records with this name, the one whose record name is shortest, and of those the first in ordinal order, so that one is chosen and always the same; else `no` |
| `kind` | Word | `spaceship` or `ground vehicle`, from `AttachDef.SubType` |
| `manufacturer`, `career`, `role` | Name | |
| `crew_count` | figure | `crewSize` |
| `cargo_scu` | figure | The sum of its cargo grids, in 1.25 m cells |
| `ore_scu` | figure | The sum of its `Container` items that hold `InertMaterials`: the Prospector's 32 |
| `hydrogen_scu`, `quantum_fuel_scu` | figure | The sums of its `FuelTank` and `QuantumFuelTank` items |
| `shield_points`, `shield_regen_points_per_second`, `power_segments`, `coolant_units` | figure | The sums of its shields', power plants' and coolers' stats, as `components` has them |
| `quantum_speed_km_per_second` | figure | Its quantum drive's speed: the first drive of its loadout, since a ship flies on one |

- **Each figure is null** where the ship has none, such as a ground vehicle's quantum drive.
- **The sums are the extraction's**, not a view's: the cargo and the tanks must be summed there, since the grids' sizes are not kept, and one rule for every figure of a ship keeps "the Asgard's shields" one plain column. Each sum is over the flattened stock loadout, nested loadouts included, at the default quality. On LIVE 4.10 they match the published figures: the Asgard's 180 SCU of cargo, 15.6 of hydrogen and 7.7 of quantum fuel, the Cutlass Black's 46, the Polaris's 576 and the Prospector's ore hold of 32.
- **A capacity** is read in whichever of the game's units it is given: `SStandardCargoUnit` in SCU, `SCentiCargoUnit` in hundredths and `SMicroCargoUnit` in millionths. A single-precision figure is taken as its shortest decimal, so that 58.8 is not 58.799999.
- **The names whose records disagree**: the command's line counts the names whose kept records differ on any figure of `ships`, naming none, so that a stock rule that picks wrongly shows. On LIVE 4.10 seven names do, and the stock record of each is the shorter or first:
  - the Constellation Taurus, whose `_GS` record has larger hydrogen tanks;
  - the five PYAM Exec editions (the Corsair, the Cutlass Black, the F8C Lightning, the Hornet F7A Mk II and the Syulen), whose `_Military` and `_Stealth` records share a name and fit other shields, power plants and coolers;
  - the Zeus Mk II CL, whose `_Collector_Indust` record fits a faster drive and more power.
- **The flattening**: each entry names its item by `entityClassReference`, or by `entityClassName` where the reference names none or a record the database lacks; an entry's own nested `loadout` stands in for its item's default loadout, which is read where the entry has none. An item already on the path that led to it is kept but its loadout not followed again, and a loadout nests at most 16 deep, so that a loadout that names its own item is read once. What is left out is counted in each kept ship's flattened loadout, so an item's own loadout shared by several ships counts once for each: on LIVE 4.10, 62 entries naming a record the database lacks and 392 loadouts in an encrypted file, mostly items' own (`SItemPortLoadoutXMLParams`).
- **A vehicle record the extraction can't read**, since a patch removed a field it reads or changed its type, is left out and counted in the command's line (`vehicle records the app can't read`), so that the places and the other ships are still written.

`ship_loadouts`, one row for each filled port of a kept ship's flattened stock loadout whose item is of a component type `components` keeps (`PowerPlant`, `Shield`, `Cooler`, `QuantumDrive`, `JumpDrive`, `Radar`, `FuelTank`, `QuantumFuelTank`), a ship's gun (`WeaponGun`) or a missile (`Missile`), by its `AttachDef.Type`: about 7,400 rows on LIVE 4.10:

| Column | Kind | What |
|---|---|---|
| `ship` | key | The ship's class |
| `item` | key | The item's class, its record's name without its struct |

- **Not the whole loadout**: its 37,347 rows are mostly mounts, screens and seats, which no scenario asks about.
- **No port's name**: what a port takes is not readable (GAME-18, `docs/game-data.md` "What Is Not There"), and the scenarios ask what a ship carries, not where.

### Items and Components

Built by #479.

**Which items**: every item a player can hold, 11,344 of the 26,901 on LIVE 4.10 (`ItemsExtraction`): an item record (`SAttachableComponentParams`, no vehicle) with a name, and shown in a shop (`SCItemPurchasableParams`), made by a blueprint (a `CraftingBlueprintRecord` whose process is `CraftingProcess_Creation`), or in a kept ship's flattened stock loadout. Not only the components, since what the player holds, a purchase line and a blueprint's item are armour, weapons and the rest too. Not every record, since doors, fixed parts and placeholders, which no player holds, would double it. The most are cargo boxes (1,376), paints (1,042) and armour and clothing.

`items`, one row for each:

| Column | Kind | What |
|---|---|---|
| `item` | key | The record's name without its struct, `POWR_AEGS_S02_Maelstrom_SCItem`, as `ship_loadouts.item` and `components.item` name it |
| `name` | Name | "Maelstrom" |
| `type` | Word | `AttachDef.Type` as the game has it: `PowerPlant`, `Char_Armor_Helmet` |
| `size` | figure | `AttachDef.Size` |
| `grade` | Word | A component's `A` to `D` from `AttachDef.Grade` 1 to 4: the field, never the description's text ("Items and Components" in `docs/game-data.md`). Null for any other item, since the game gives every item grade 1 unless set, and where it is outside 1 to 4 |
| `class` | Word | `Civilian`, `Competition`, `Industrial`, `Military` or `Stealth`, from the description's `Class:` line, compared without case, null where it has none or another: 347 items have one |
| `manufacturer` | Name | The maker's `Localization.Name`, null where it has none (2,945 items) |

`components`, one row for each of the 676 ship components of the types `PowerPlant`, `Shield`, `Cooler`, `QuantumDrive`, `JumpDrive`, `Radar`, `FuelTank` and `QuantumFuelTank` that `items` keeps, with its stats, each null where it doesn't apply:

| Column | Kind | What |
|---|---|---|
| `item` | key | The item's record |
| `power_segments` | figure | A power plant's output: the `Online` state's generation of `Power` |
| `power_draw_segments` | figure | What it draws in its `Online` state |
| `shield_points`, `shield_regen_points_per_second` | figure | `MaxShieldHealth`, `MaxShieldRegen` |
| `shield_downed_delay_seconds`, `shield_damaged_delay_seconds` | figure | `DownedRegenDelay`, `DamagedRegenDelay` |
| `coolant_units` | figure | A cooler's output of `Coolant` in its `Online` state |
| `quantum_speed_km_per_second` | figure | `driveSpeed`, from metres a second |
| `spool_seconds`, `cooldown_seconds` | figure | `spoolUpTime`, `cooldownTime` |
| `capacity_scu` | figure | A fuel tank's `ResourceContainer.capacity` |

- **The resources' figures** are read in whichever of the game's units a delta gives: `SPowerSegmentResourceUnit` in segments, `SStandardResourceUnit` in units, and `SMicroResourceUnit` in millionths. On LIVE 4.10 the Maelstrom gives 20 segments, the FullStop shield 10,560 points and 2,006 a second, drawing 4, the Arctic cooler 46 units of coolant, and the Odyssey drive 238,314.3 km/s with 6.9 s of spool.
- **An item record the extraction can't read**, or a blueprint's, is left out and counted in the command's line (`item records the app can't read`), as a vehicle's is, but only where a shop, a blueprint or a stock loadout names it, so that a door a patch changed is not counted. A ship whose stock loadout holds one keeps its row, without that item in its sums or `ship_loadouts`.

**Left out**: heat and a quantum drive's fuel use (#376), a shield's twelve resistances and absorptions, which no scenario asks for, and a radar's figures, which were not probed.

### Blueprints

Built by #480.

`BlueprintsExtraction` builds the four tables.

`blueprints`, one row for each `CraftingBlueprintRecord` whose process is `CraftingProcess_Creation` and names an item the database holds: 1,633 of the 1,635 on LIVE 4.10:

| Column | Kind | What |
|---|---|---|
| `blueprint` | key | The record's name without its struct, `BP_CRAFT_POWR_JUST_S00_Jennet_SCItem` |
| `item` | key | The item it makes, as `items.item` names it. Three are items `items` doesn't keep, since they have no name |
| `craft_minutes` | figure | Its first tier's `craftTime`, its days, hours, minutes and seconds in minutes: 8 for the Jennet, 151 at the most and 3.3 at the median. Null for a blueprint with no tier |
| `default_blueprint` | Word | `yes` for the 8 of `defaultBlueprintSelection`'s 9 that make an item (the ninth, dismantling, makes none), else `no`; not `default`, which SQL reserves |

`recipe_parts`, one row for each material of a blueprint's first tier, the tree of costs flattened: 4,354 rows.

| Column | Kind | What |
|---|---|---|
| `blueprint` | key | |
| `slot` | Name | The slot's name, the text of its select's `nameInfo.displayName`: "Shell". A select whose name has no text, such as the outer `ASPECTS`, gives its options none, and a slot under it takes the nearest name above it; 12 materials have none |
| `resource` | key | The refined resource, as `resources.resource` names it; null for an item |
| `item` | key | An item it takes, such as a creature's part (on 259 blueprints); null for a resource |
| `amount_scu` | figure | A resource's amount |
| `item_count` | figure | An item's quantity |
| `least_quality` | figure | `minQuality` |
| `pick_count` | figure | Null where every option is taken. Where a select takes fewer of its options than it has, its `count`, given to every material under it, the nearest such select's, so that a choice inside a choice would give its own; LIVE 4.10 nests none. 2 on the three recipes on LIVE 4.10 that take any two of three |

`resources`, one row for each `ResourceType`, 207 on LIVE 4.10, so that #482's rocks find theirs without a change here: `resource` (key), `name` (null for the 3 with no text; the game's markup, such as `CO<font size="%d">2</font>`'s, left out), and `refined` (key: the resource it is refined into, which 30 ores have; null for a refined resource and a gem), so that a recipe's material joins to the ore it is mined as.

`blueprint_pools`, one row for each entry of a `BlueprintPoolRecord`: `pool` and `blueprint` (keys), 838 entries in 176 pools. The weights are left out, since how a blueprint is drawn from a pool is not stated.

- **What is left out is counted** in the command's line, naming none, each record once:
  - a reference of a blueprint, a recipe, a resource, a pool or the default blueprints to a record the database lacks, and a material's or a pool entry's that names none (`blueprint references naming no record`, 3 on LIVE 4.10, two of them the pool entries that name no blueprint). A material that names no record is left out of its recipe, and a blueprint whose item the database lacks is left out;
  - a blueprint, resource, pool or crafting parameters' record the extraction can't read, a recipe with a cost of a struct it doesn't know among them, so that no recipe is written short (`blueprint, resource or pool records the app can't read`). The references to no record such a record held are not counted beside it.
- **The items a blueprint makes** are kept among `items` ("Which items"), since `BlueprintsExtraction` gives `ItemsExtraction` the set of them.

### Contracts, Factions and Standings

Built by #481, with the legacy contracts by #535. `ContractsExtraction` builds the seven tables.

| Table | Columns | What |
|---|---|---|
| `factions` | `faction` (key), `name` | Each of the 39 `FactionReputation` records, its name null for the 2 with only a placeholder |
| `ladders` | `ladder` (key), `name` | Each standing scope, a ladder as a player says it: 39 of the 46, without the 7 whose every standing is named only by a placeholder (`<= PLACEHOLDER =>`, the `Faction_Band_` and `Guild` scopes) |
| `standings` | `ladder`, `standing` (keys), `name`, `min_reputation` (figure) | Each standing of a kept ladder, in the ladder's order, and the reputation it needs (`minReputation`, an `int64`): 267 |
| `contracts` | below | Each released contract, a legacy contract's included: 2,260, 386 of them legacy |
| `areas` | `area`, `place` (keys) | Each `MissionLocality` record with each of its places, and each place a released contract's `ContractPrerequisite_Location` or a legacy contract's entry names, as itself: 239 rows |
| `contract_areas` | `contract`, `area` (keys) | Each area a contract's handler, the contract itself or a legacy contract's entry names: 2,387 |
| `contract_pools` | `contract`, `pool` (keys), `pool_chance_share` (figure) | Each blueprint pool a contract gives, once, and its `chance`: the chance the pool is given, not that a blueprint of it is, which is not stated: 968 |

**Which contracts**: those of a `ContractGenerator`'s handlers in the fields that hold a `Contract` or a `CareerContract` (`contracts`, `introContracts`, `serviceBeaconContracts` and `PVPBountyContract`), where neither the contract nor its handler is `notForRelease`. On LIVE 4.10 that keeps 1,874 of the 2,587 these fields hold: 352 are not for release themselves, and 361 more are in a handler that is not. The handler's flag is kept since none of the 346 contract definitions in the developer's logs named a contract only such a handler holds. A legacy handler's 419 `ContractLegacy` records, of another struct, are read as "The legacy contracts" below gives.

**The legacy contracts**: a `ContractGeneratorHandler_Legacy`'s `legacyContracts`, read through the `MissionBrokerEntry` each names, since the record holds little of its own (`docs/game-data.md` "A Legacy Contract"). Each is a row of `contracts` and its areas, as a contract's are, so that the ledger's join by ID (`docs/ledger-runs.md` "A Contract's Faction"), the views and the allow-list need no change. Its columns come from:

| Column | From |
|---|---|
| `id`, `name` | the `ContractLegacy`'s `id` and `debugName` |
| `title` | the entry's `title`, its tokens left out as a contract's `Title` is |
| `kind` | the entry's `type`, its `MissionType` record's name without its struct: `Hauling_Planetary` |
| `faction`, `ladder` | the `factionReputation` and `reputationScope` of the entry's one `SReputationMissionGiverRequirementParams` in `reputationRequirements.expression`, null as a contract's are where a record is missing or the ladder is a placeholder's |
| `min_standing`, `max_standing` | that requirement's `standing` and its `comparison`: for `GreaterThanOrEqualTo`, the standing and the last standing of its ladder, in the ladder's order; for `EqualTo`, the standing as both; both null on a placeholder's ladder, whose standings `standings` leaves out; for any other comparison, or an expression of more or fewer than one requirement, both null and the entry counted as unreadable |
| `gives_reputation` | the amount of the entry's `missionResultReputationRewards` for its own faction and ladder, taken from the first list that holds one, by the rule a contract's `ContractResult_LegacyReputation` follows: 0 where none does, and null where the amount's record or the requirement's faction is missing, or the requirement can't be read and a list holds an amount, so that "none" and "not known" stay apart and no faction's amount is taken for another's |
| its areas (`contract_areas`) | the entry's `localityAvailable`, a locality's record, or its `locationMissionAvailable`, a place as an area of itself, each counted where the places' table lacks it as a contract's prerequisites are; never its handler's `defaultAvailability` |
| its pools (`contract_pools`) | none, since the entry gives no blueprint |

- **Which legacy contracts**: those whose handler, the `ContractLegacy` itself and its entry are each released, so that a contract held back anywhere is left out, as a career contract held back by its handler is: 386 of the 419 on LIVE 4.10. The developer's logs named 54, all among them. Each of the 386 has a faction, a title, a range of standings, a fixed amount of reputation and an area.
- **Why the last standing for "at least"**: the views read a contract as offered from its `min_standing` through its `max_standing` (`docs/crew-member-query.md` "The Views"). The top of the ladder says "from this standing on" in that form, where a null would read as no range.
- **What is counted**, in the lines a contract's are: a reference of the contract or its entry to a record the database lacks, or an empty one where one is needed (a contract with no entry); and an entry the extraction can't read, by the rule of "The Rules for Every Table", which leaves that contract out and keeps the rest of its handler's (`RecordWalk.TryRead`). An entry kept with no standings for its comparison or its requirements is counted the same way. None is counted on LIVE 4.10.
- **Left out**: the entry's aUEC reward (`missionReward.reward`), which no other contract has, so that `contracts` keeps no column only the legacy contracts fill; its `missionDifficulty`, as a contract's difficulty is; its giver and organisation; and the `MissionBrokerEntry` records no released `ContractLegacy` names. What the other four reward lists stand for is not stated, so only the first that holds an amount is read.

`contracts`:

| Column | Kind | What |
|---|---|---|
| `id` | key | Its GUID, in lower case with hyphens, the exact key ("How the Game's Names Join" in `docs/game-data.md`) |
| `name` | Word | Its `debugName`, which `Game.log`'s marker names; a name may stand for two contracts |
| `title` | Name | The text of its `Title` parameter, each `~mission(…)` token left out and the spaces, colons and dashes it leaves at the ends trimmed; null where it has none or nothing is left: 2,094 have one |
| `kind` | Name | Its template's record name without its struct: `Bounty` |
| `faction`, `ladder` | key | Its handler's `factionReputation` and `reputationScope`, null for a handler that names none, as a list's doesn't, or one the database lacks, and the ladder null too where it is a placeholder's, which `ladders` leaves out: 320 contracts have no faction |
| `min_standing`, `max_standing` | key | A career contract's `minStanding` and `maxStanding`, null with no range or for another contract: 1,928 have a range |
| `gives_reputation` | figure | The fixed amount (`reputationAmount`) of its `ContractResult_LegacyReputation` for its own faction and ladder, else for its faction, else, where its handler names no faction, of its first, as its size, never below 0, so that no sign reaches the LLM (`docs/crew-member-query.md` "The Views"). 0 where it gives none, and null where a `ContractResult_CalculatedReputation` stands for it, or the amount's record or the handler's faction's is missing, so that another faction's amount is never taken for its own and "none" and "not known" are said apart: 1,996 give a fixed amount, 261 none and 3 a calculated one |
| `reputation_outcome` | Word | Which way `gives_reputation` goes: `gain`, `loss` where it takes reputation away, or `none` at 0, and null where the amount is (`Outcomes.OfReputation`) |

A legacy contract's columns come from its entry, as "The legacy contracts" gives; the counts above include them.

- **The areas' keys** are the records' full names, `MissionLocality.Nyx` and `StarMapObject.Levski`, so that a locality and a place of the same name stay two areas. A place the places' table lacks is left out of its area and counted in the command's line (`contract places the places lack`, 16 on LIVE 4.10), and a contract's area of such a place alone is left out with it. A locality's place is written once, and a handler's places count only where it keeps a contract.
- **Areas apart from contracts**: a locality holds a body with its moons and stations, so a row for each contract and place would be tens of thousands of rows, where 20 localities hold them once. 194 released contracts name no area.
- **What is left out is counted** in the command's line, naming none, each record once: a reference of a handler, a contract, a result or a prerequisite to a record the database lacks, and an empty one where a record is needed (`contract references naming no record`, 1 on LIVE 4.10), and a generator, faction, scope or locality record the extraction can't read (`contract, faction or standing records the app can't read`).
- **Left out**: the crime stat and the other prerequisites, the difficulty, the time to complete, whose unit is not stated, a calculated reward, which the game's servers work out, the `MissionBrokerEntry` records but the legacy contracts' entries, and the givers, whose places are text. The ledger names a contract run's faction from `contracts` and `factions`, reading the files itself (`UniverseFile.ReadContracts`, "A Contract's Faction" in `docs/ledger-runs.md`).

### Mining and Refining

Built by #482. `MiningExtraction` builds the five tables.

| Table | Columns | What |
|---|---|---|
| `provider_places` | `provider`, `place` (keys) | Each `HarvestableProviderPreset` tied to its place, through the places' walk of the containers: 25 of the 49 on LIVE 4.10, every planet and moon of Stanton and Pyro that has one |
| `provider_rocks` | `provider` (key), `mined_by` (Word), `rock` (key), `rock_share` (figure) | Each rock a provider's group may hold: `mined_by` is `ship`, `vehicle` or `on foot`, from the group's name (`SpaceShip_Mineables`, `GroundVehicle_Mineables`, `FPS_Mineables`), and `rock_share` its `relativeProbability` over the sum of its group's, a harvestable that is no rock counted in the sum. Salvage, plants and a group of another name are left out. A rock two harvestables of a group spawn is one row, their weights added, and two groups of one name are one group: 351 rows, 222 for ships, 54 for vehicles and 75 on foot |
| `rocks` | `rock` (key), `name` | Each `MineableComposition`, the record's name without its struct, and the text of its `depositName`: "Quantainium (Raw)". 249, 238 of them named |
| `rock_parts` | `rock`, `ore` (keys), `least_share`, `most_share` (figures) | Each ore of a rock, the `ResourceType` its part's `MineableElement` names, as `resources` keys it, and its least and greatest share of the rock as fractions (`minPercentage` 5.7 is 0.057). An ore of two parts, as Quantainium's rock holds (5.7 to 11.7 % and 28.3 to 78.3 %), is one row from the least of its least shares to the greatest of its greatest, since the key is the rock and the ore: 1,112 rows, of 40 ores |
| `refining_methods` | `method` (key), `name`, `speed`, `yield` (Words, the game's `refiningSpeed` and `refiningQuality`: `Slow`, `Careful`) | The 9 refining methods, `RefineNormal` and the eight `ProcessingType-…`, and the text of each one's `processName`: "Dinyx Solventation". Not `quality`, which is a figure's ending |

- **A provider's place**: the places' walk reads, in each external container it opens from a `Child` that carries a `starMapRecord`, the body's `<body>/pivot.entxml`, and ties each `HarvestableProviderComponent`'s `preset` to that record (`ObjectContainers.Providers`). A `pivot.entxml` it can't read ties none, so that the places never fail for the mining's sake. A provider tied to no place the places' table holds is counted in the command's line (`mining providers tied to no place`, 24 on LIVE 4.10): the belts, the Lagrange fields and the clusters, which name their provider in binary `.soc` entries the app doesn't read, and the events and derelicts (#489). Their rocks are in `provider_rocks` all the same.
- **What is left out is counted** in the command's line, naming none: a reference of a harvestable, a rock or a part to a record the database lacks, or none where one is needed (`mining references naming no record`, 2 on LIVE 4.10), and a provider, rock or refining record the extraction can't read (`mining or refining records the app can't read`).
- **A share is within one group at one place**, never across groups or places, since the groups' probabilities are on different scales (#378). So no table holds a figure that compares two places.
- **Left out**: decay (#378), a part's probability and the mining figures (instability, resistance, the optimal window), which no scenario asks for, and a refining method's yield, time and cost, which the archive lacks.

### What Is Not Known

Each is said as not known, in `query`'s description (#483, #484), and #485 measured heat and where a resource is best (`docs/crew-member-views-measured.md` "The Universe's Views Measured"; where it is best was held once `resource_sites` left out `rock_share`, #495): heat and a quantum drive's fuel use (#376); decay and where a resource is best found across places (#378); prices and which shop sells an item (UEX's, `docs/security/cloud-services.md` "The Price Download"); what a port takes (GAME-18, `docs/game-data.md` "What Is Not There"); a calculated reward and what the board offers now; how a blueprint no released contract gives is got, unless it is a default one; and a refining method's figures.

### Its Size

An estimate on LIVE 4.10 from `docs/game-data.md` "A Measure of the Whole", in SQLite's pages:

| Tables | Rows | Size |
|---|---|---|
| The places | | 0.47 MB |
| `items` | about 11,000 | 1.2 MB |
| `recipe_parts`, `blueprints`, `resources`, `blueprint_pools` | about 9,000 | 0.6 MB |
| `contracts` and their areas, pools, factions and standings | about 6,000 | 0.6 MB |
| `ship_loadouts`, `ships`, `components` | about 7,000 | 0.4 MB |
| Mining and refining | about 1,000 | 0.05 MB |
| **The file** | | **about 3.3 MB** |

That is within the few megabytes estimated from the probes' measure (`docs/game-data.md` "A Measure of the Whole"). The places measured 0.34 MB in the file ("Its Memory"), below the estimate, `ships` and `ship_loadouts` 0.44 MB, `items` and `components` 1.07 MB, the blueprints' four tables 0.60 MB, the contracts' seven 0.91 MB, above the estimate, and the mining's five 0.10 MB, the file 3.51 MB. A file over 5 MB is filed as a limitation, so that the choice of what to keep is made again from the measure.
