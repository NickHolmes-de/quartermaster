# The Places

Where a place is, and the nearest place that offers a service, answered from the game's own data: "where is Shepherd's Rest", "where's the nearest repair". Each player builds a store of places from their own `Data.p4k`, once per patch, with the settings window's Game Data page, which runs the console command `game-data update` in a child process. The app answers from that store and never opens the archive while it runs. The data is never committed and never shipped ("The Store").

This passes the test for a feature (`docs/brief.md` "The Test for a Feature"): the starmap is hard to search in flight, and the game names no nearest service at all. The LLM only writes a query over the places' view and functions and words its result (`docs/voice-llm-views.md` "The Places' Views and Functions"), so that every fact and distance it says is one the code found.

This is the design of #167, from a probe of LIVE 4.10 (`sc-alpha-4.10.0`, 4.10.201.48085, build 13220821). It is built by #170 to #176. #169 decided that the LLM passes a place's name as text, matched in code.

## What the Probe Showed

- **The places are in the DataForge database**, `Data\Game2.dcb` (341 MB, ZStandard in the archive). The archive's other starmap entries are textures and models.
- **2,133 `StarMapObject` records**, each with a name (a key into `global.ini`), a type, a parent, an amenity list and a starmap visibility. 915 of them are shown on the starmap with a name, holding 761 distinct names.
- **25 amenity types** (`StarMapAmenityTypeEntry`), the services a place offers: Vehicle Services on 348 places, Docking on 50, Clinic on 52, Hospital on 6, Refinery on 31, shops, hangars and pads.
- **No position in the database.** Positions are in the systems' object containers (`.socpak`, ZIP archives inside the archive). Each `Child` element has a `pos`, relative to its parent, and a `starMapRecord` that is a `StarMapObject`'s GUID. Walking each system's container one level of external containers deep opens 852 containers in 1.3 s. That places 983 records, among them 106 of the 115 shown places with Vehicle Services. Deeper levels add only asteroids and points of interest.
- **The answers the feature was asked for:**
  - Shepherd's Rest is an outpost on Bloom (Pyro III), with a large landing pad, a freight elevator and vehicle sales.
  - The nearest Vehicle Services to it are Windfall (780 km) and Orbituary (1,200 km).
  - The nearest to Port Tressler is New Babbage (150 km).
- **Where the player is, on 4.10**: the stop's name is the quantum target's destination (`docs/ledger-legs.md` "A Stop's Name"), an entity name from the containers (`OOC_Stanton_1b_Aberdeen`, `levski_all-001`). The containers' `entityName` matched 1,509 of the 1,511 jumps to fixed places in the developer's logs. The rest of the jumps went to mission beacons, party markers and dynamic nav points (`MISSION_QT_…`, `PartyMemberMarker_…`, `NavPoint_Dynamic_…`), which are no place.
- **The build**: `build_manifest.id`'s `RequestedP4ChangeNum` is the number `Game.log`'s first line names as `Build(<n>)`, so that a store can be matched to the game exactly.
- **A full extraction** takes about 3 s on LIVE: the archive's directory 0.4 s, the database 0.7 s to decompress and 0.1 s to read, `global.ini` (10 MB), and the containers 1.3 s.

## The DataForge Database

`Game2.dcb` is CIG's binary database of records (`DataForgeDatabase` in `Mags.GameData`'s `DataForge/`). It reads a database from its bytes, and gives the records of a struct, an instance's fields by name, references resolved to records, and the strings of both tables. Version 8, as LIVE 4.10 has it:

- **The header**: an `int32` 0, the version (`int32` 8), 8 bytes, then 26 `int32` counts, 120 bytes in all. In order:
  - struct definitions, property definitions, enum definitions, data mappings and records
  - the values: booleans, `int8`, `int16`, `int32`, `int64`, `uint8`, `uint16`, `uint32`, `uint64`, singles, doubles, GUIDs, strings, locales, enums, strong pointers, weak pointers, references and enum options
  - the first string table's length, and the second's.
- **The tables follow in that order**, then the value arrays (the integers, then booleans, singles, doubles, GUIDs, strings, locales, enums, pointers, references and enum options), then the two string tables, then the data section.

  | Table | Bytes per entry |
  |---|---|
  | A struct definition: name, parent, field count, first field, instance size | 16 |
  | A property definition: name, struct, data type, conversion, padding | 12 |
  | An enum definition | 8 |
  | A data mapping: instance count and struct | 8 |
  | A record: name, file name, an unknown `uint32`, struct, GUID, instance index | 36 |

- **The strings**: the definitions' and records' names are offsets into the second table; the file names and every string, locale and enum value are offsets into the first. Both hold null-terminated UTF-8. A record's name and file name stay offsets until read, and a string of the first table is decoded once for each offset, so that a type's name many records share is one string; a test against a fixed name, such as a type that is `Star`, compares the bytes.
- **The data section** holds each data mapping's instances in turn, each of its struct's size. A record is the instance at its index among its struct's.
- **An instance's fields** are its struct's fields after its parents', in order. A field inline is its value; an array (a non-zero conversion) is a count and a first index into the value array of its type, or into its struct's instances for a class.
  - A reference is a `uint32` and a GUID: 20 bytes.
  - A pointer is a struct and an index: 8 bytes.
  - A class inline is the struct's fields.
- **A GUID is stored in DataForge's order**: an `int16` c, an `int16` b, an `int32` a, then the last eight bytes reversed. Read that way, it matches the containers' `starMapRecord` text exactly.
- **The check**: the data section must end exactly at the file's end. The reader refuses another version, or a file that fails the check, so that a patch that changes the format fails with a message rather than wrong places.

## The Extraction

### The Command

- **`mags game-data update`** builds the universe's file for one channel (`docs/universe-store.md` "The Universe's File"), and deletes the channel's old JSON store of places if it is there. It reads the archive the way the bindings tool does (read-only, shared with a running game, GAME-3), and writes only the file.
  - **The folder**: `--game-folder` when given; otherwise the running game's (`GameInstall.FromExecutable`); otherwise the setting's override (`GameInstall.FromSetting`); otherwise LIVE in the default install folder, in `GameFolders.Find`'s order (`docs/game.md` "The Folder and the Channel"). The Game Data page passes the folder the app finds that way (#174).
- **The Game Data page's "Update game data"** sends `updateGameData`, and the background app runs the command as an action (`GameDataUpdate`, `docs/app-pipe.md` "The Actions"), so that the archive's code still runs only in a short-lived process (ADR 0052):
  - **The folder** is the one `GameFolders.Find` gives, whose setting `GameFolderCheck` passed (GAME-21). A folder that is not there is refused with `noGameFolder` before anything starts, and the page says to start the game or set the folder in General.
  - **The child** is the app's own executable, by the full path it runs from, started directly, never through the shell, with no window and each argument on its own (`game-data`, `update`, `--game-folder`, the folder), through `ILauncher.RunAsync` (LOCAL-14). Its output and errors are read to their end and dropped, so that none reaches the app's log, and its input is closed.
  - **The child opens no console**: the command opens a console window for itself only when its output is not redirected (`ConsoleSession`), so that none shows over the game.
  - **Its outcome** is the exit code alone: 0 is `done`, 2, no `Data.p4k` or a folder taken for no channel's, is `noGameArchive`, and any other, or a start Windows refused, is `failed`. The log says the exit code, or Windows' error code, and neither the folder nor the output.
  - **It runs to its end** when the window closes, with no progress and no cancelling, since it takes seconds. As the app stops it is no longer waited for, and the child runs on to its end by itself.
  - **The new file is read** as a replaced one is, by the watcher, and once more as the action ends, so that the tray's note, the overview and the page follow with no restart. An update of another channel than the one loaded, as LIVE's with no game running after PTU was played, loads that channel's file, as a start would. The build comes from the file's header, never from the child's output.
  - **It prints one line**: `Wrote <n> places, <m> ships, <k> items, <b> blueprints and <c> contracts from LIVE, 4.10.201.48085 (build 13220821) in <t> s`, followed by `, with 2 types the app doesn't know` when the game has types or amenities the tables lack, and by what the ships', items', blueprints' and contracts' extraction left out (`docs/universe-store.md` "How the Extraction Writes It"), or the error. On LIVE 4.10 that is 1,974 places, 314 ships, 11,344 items, 1,633 blueprints and 2,260 contracts in about a second (0.9 to 1.2 s published), with `Anomaly` and `NavPoint` the two types it doesn't know.
  - **It exits** 0 when the file is written, 1 when the extraction or the write fails or SQLite's DLL can't be loaded (the file stays as it was), and 2 when the folder holds no `Data.p4k`.
  - **A damaged or mid-patch archive** ends it with that one line too, never a stack trace: the parsers turn every format fault into `InvalidDataException`, which the command catches. `P4kArchive` checks each offset and size against the file's length, and each size against what an array holds, before it seeks or allocates; `CryXml` wraps a text file's `XmlException` and checks each binary name as XML's; `ObjectContainers` reads a container's main file up to 512 MB (`LargestMainFile`); and `DataForgeDatabase` checks every count against its table before it allocates.
- **`mags game-data status`** says, for each channel's universe's file, LIVE's first and then by channel (`UniverseFile.Paths`), its build and when it was built, from the file's header alone, and whether that matches the build the first line of the channel's `Game.log` names. It finds a channel's folder beside the one `game-data update` would take (`...\StarCitizen\PTU` beside `...\StarCitizen\LIVE`), and takes `--game-folder` too. It exits 0, or 1 when a file can't be read or SQLite's DLL can't be loaded.
- **The code** is `GameDataCommand` in `src/Backend/Mags/ConsoleCommands/`, which runs `GameDataExtraction` in `Mags.GameData`'s `Extraction/`; it runs `PlacesExtraction`, with `BuildManifest`, `GlobalIni` and `ObjectContainers`, the walk of the containers, `ShipsExtraction` (`docs/universe-store.md` "Ships"), `ItemsExtraction` ("Items and Components") and `BlueprintsExtraction` ("Blueprints").
- **Its memory**: the database is read whole, so the command's process peaks at about 0.5 GB for a few seconds. Its compressed bytes are never held beside it: an entry is decompressed straight from its range of the archive. `global.ini` is kept as its UTF-8, indexed by where each key and value lie, and a value is decoded only when a place asks for it. A directory entry's name becomes a string only for an entry the command wants. That is a short-lived process of its own, never the background app (`docs/app-commands.md` "The Console Commands").

### What Is Read

1. `build_manifest.id`: the branch, the version and `RequestedP4ChangeNum`, as the bindings tool reads them.
2. `Data\Game2.dcb`: every `StarMapObject` with its name key, type, parent, amenities and `hideInStarmap`; each `StarMapObjectType`'s name; each `StarMapAmenityTypeEntry`'s `name`.
3. `Data\Localization\english\global.ini`: the English names, as `docs/bindings.md` reads them.
4. `Data\ObjectContainers\PU\system\<system>\<system>system.socpak` for `stanton`, `pyro` and `nyx`, and each external container they name, one level deep. Each `Child`'s position is its parent's plus its own `pos` turned by the parent's rotation (`rot` is w, x, y, z). A `Child` with a `starMapRecord` gives that place its position and its `entityName`. The systems are found by that folder pattern, so that a new system arrives with the next update.
5. In each external container opened from a `Child` with a `starMapRecord`, the body's `<body>/pivot.entxml`: each `HarvestableProviderComponent`'s `preset`, the mining provider tied to that place (`docs/universe-store.md` "Mining and Refining").

### What Is Kept

- **A place**: a `StarMapObject` whose parents lead to a star, and whose name is in `global.ini`. Its parents are kept even when hidden, so that "on Bloom, in Pyro" can always be said. Templates and mission beacons have no such parents, and drop out.
- **Its fields**:
  - its record's name, as its key
  - its English name
  - its kind
  - its parent's key
  - whether the starmap shows it
  - its position in metres, or none
  - its services
  - the entity names that stand for it
  - its own description, or none.

  Nothing else of the record is kept.
- **The entity names**: on LIVE 4.10, 4 places have more than one, so that two stops in the ledger can be one place ("Stops Named by the Store").
- **The description** is the record's `description`, a `global.ini` key as the name is: the starmap's text about the place. On LIVE 4.10, 922 of the 923 shown places have one, but only 241 are a place's own: 18 texts are shared by 528 places, mostly outposts and asteroids. Every planet, moon and city has its own, as do 47 stations and 142 outposts. Their median is 93 characters, 171 at the 90th percentile and 585 at most; 145 hold markup and 34 hold digits. So it is kept:
  - **Only when it is the place's own**: its cleaned text is shared by fewer than 3 of the places kept, so that a template text ("a mining outpost…") gives nothing.
  - **Cleaned**: the markup taken out (a literal `\n` as a space, a tag in `<…>` and a `~name(…)` token removed), then the characters GAME-13 replaces, then runs of spaces made one.
  - **Capped at 300 characters**: cut after the last sentence's stop within them, else at the last space, with nothing added, so that a long text gives its opening.
  - **Never a figure**: its digits stay in the text, and the `places` view holds it without each sentence that holds one, so that the LLM speaks none (`docs/voice-llm-views.md` "The Places' Views and Functions").
  - **The code** is `PlaceDescriptions` in the extraction, and a database whose `StarMapObject` lacks the field gives every place none.
- **The kind**, from the game's type: `SolarSystem` a system, `Star` a star, `Planet` a planet, `Moon` a moon, `LandingZone` a city, `Manmade` and `Manmade_VisibleOnInteraction` a station, `Outpost` and `Outpost_InvalidQT` an outpost, `Asteroid` and `Asteroid_ValidQT` an asteroid, `JumpPoint` and `ManmadeJumpPoint` a jump point, `PointOfInterest` a point of interest, and the rest a place. A type the table lacks is counted in the command's line, so that a patch that adds one shows.
- **The services**, from the amenity's `name`. An amenity the table lacks is kept by its name, written to none of the crew member's tables, so that no query reaches it, and counted in the line:

  | Service | The game's amenities |
  |---|---|
  | `vehicle_services` | Vehicle Services (repair, refuel and rearm at the pad) |
  | `docking` | Docking |
  | `medical` | Hospital, Clinic |
  | `refinery` | Refinery |
  | `cargo` | Commodity Trading - Freight Elevator, Commodity Trading - Loading Dock |
  | `weapons` | Buy Weapons |
  | `ship_items` | Buy Ship Items and Weapons |
  | `armour` | Buy Armor |
  | `clothing` | Buy Clothing |
  | `buy_ship` | Buy Vehicles, Buy and Rent Vehicles |
  | `rent_ship` | Rent Vehicles, Buy and Rent Vehicles |
  | `hangar` | Hangar S, M, L and XL |
  | `landing_pad` | Landing Pad S, M, L and XL |
  | `garage` | Garage |
  | `food` | Food Court |

  That Vehicle Services is where a ship is repaired, refuelled and rearmed is the game's icon and common knowledge. `docs/acceptance.md` step 41 checks it in game.
- **The hierarchy is the game's**, quirks included: on 4.10 Pyro IV's parent is Pyro V, and the Lagrange stations' parent is the star, not a planet.

## The Store

The store of places is the places' tables of the universe's file, a SQLite database per channel, read whole into memory (`docs/universe-store.md` "The Universe's File", which says how it is written, read and refused).

- **Each player builds it from their own `Data.p4k`**, once per patch, so that an answer matches the build they play, and the repo and the executable hold none of CIG's data. A table the developer extracted and committed, as the default bindings are, would put CIG's data in a public repo and match only the developer's patch; a community dataset would be an outside service with its terms and a key, and might not match the player's build.
- **The app answers only from the store** and never opens the archive while it runs: reading it at each question would decompress hundreds of megabytes, take seconds and half a gigabyte, and put the archive's code on every answer's path. The extraction runs in a short-lived process of its own (ADR 0052), so that the background app never holds the archive or that peak, and `Mags.Places`, which the background app calls, holds no archive code, which stays in `Mags.GameData` (`docs/app-wiring.md` "The Projects").
- **The archive's readers are the repo's own code**, with no package: the formats the app needs are small, and no package in reach was known to build under NativeAOT. The DataForge reader checks the format's version and that its data ends where the file does, so that a patch that changes the format fails the update loudly and leaves the store as it was.

- **One file per channel**: `%LOCALAPPDATA%\Mags\universe\<CHANNEL>.db` (`docs/app-files.md` "Where Its Files Live"), since LIVE and PTU differ. On LIVE 4.10 it holds 1,974 places, 850 of them shown and 980 with a position, in a file of 0.34 MB.
- **Written whole**, to a temporary file in the folder that then replaces the file, so that the background app never reads half of one.
- **Loaded** by the background app as it starts, whatever voice's state, and again when the file's last-write time changes, so that an update made while it runs takes effect: into the crew member's store, and into the `PlaceStore` and `PlaceIndex` the app's code asks (`PlacesStatus`). A file of another format is refused, and counts as no file, so that the views hold no place; the tray says so apart from a missing file ("Knowing When to Update"). So is any other file the reader refuses, or the index can't take, named in the log by its message or the exception's type alone, so that no such file reaches the views or throws into the app.
- **A read that fails**, as while a scanner holds the file, is logged by the exception's type, and the file counts as missing until the next check (a change of the file or a game start), which reads it again though its last-write time has not changed. Only a read that gave a store or a refusal keeps the file's time.
- **Never committed, never shipped**: it lives only in the player's folder. The command has no option to write it anywhere else, and the tests build made-up files (DEV-7).
- **No personal data**: it holds only the game's data. It is still never sent whole anywhere: a query's result carries only what the views hold (`docs/voice-llm-allow-list.md` "The Allow-List").

## Knowing When to Update

The store is the universe's file, so the check is of the file's header's build (`docs/universe-store.md` "Its Header"), and the notes and the menu item say "Game data", as `docs/universe-store.md` "How the Extraction Writes It" gives them.

- **At each game start**, the build `Game.log` names (`BuildNamedLine.Build`) is compared with the file's for the game's channel (`PlacesStatus`, `docs/app-wiring.md` "The Wiring"), by one check, `UniverseFile.Stale`, which `game-data status` uses too. `PlacesStatus` keeps the outcome as the union `PlacesState(NotWanted, NotBuilt, Refused, Stale, Matches)`, each case holding only its own details (the refusal's reason, the two builds), and the tray's note and the log's reason are exhaustive switches over it. `NotWanted` holds only until the app's start has loaded the store, so the note shows from then on, whatever voice's state.
- **On a mismatch, or with no store**:
  - the tray shows a note on its own line ("Game data: update after the patch", or "Game data: not built yet"), as a note, not a problem
  - the tray menu offers "Update game data", which opens the settings window at Game Data
  - the settings window's Game Data page shows the store's build against the game's and says it needs updating, from `gameDataState` (`PlacesStatus`, `docs/app-pipe.md`), and offers "Update game data" ("The Command")
  - the app's log says the two builds, and names no place.
- **A file of an older format**, as after an app update that changes the file's tables, is refused, and the tray says "Game data: update needed" with the same menu item, so that the player is told to run the update once rather than that the file was never built. The log says the file's format and the app's. A file the reader refuses for another reason says the same, with its reason, or SQLite's error code alone.
- **A stale store still answers.** Between patches, CIG seldom moves a place, so the views answer from it. The answer says the store is from another build than the game, and the tray's note does too: the view `now` holds `charts_dated`, "yes" while the store is stale, from the same state as the note (`PlacesStatus.ChartsDated`), and `query`'s description says to add, in the world, that the charts may be out of date when it is "yes" and the answer is about a place, never naming a patch or a build (`docs/crew-member-query.md` "The Views"). With no store, or no build known yet, it is "no", as the tray shows no such note then. With no store, the views hold no place, and a place asked about is said as not on the charts.
- **The tray's note goes** once the store's build matches, or there is a store and no build is known yet: the app reads the store again when its file changes, so the note goes as soon as `game-data update` has written it.

## Answering From the Store

### Finding a Place by Name

The LLM passes the name as the player said it to `place_named` or `distance_km`, and the code finds it (#169):

- **Normalised the same way on both sides**: lower case, accents removed, apostrophes dropped, hyphens and other punctuation as spaces, runs of spaces as one, and Roman numerals as digits ("Pyro III" is "pyro 3").
- **Matched in steps**: an exact normalised name; then names that hold every word given; then names within an edit distance of a fifth of their length (Damerau-Levenshtein), so that "Shepard's Rest" finds "Shepherd's Rest".
- **Worked out once**: each place's name is normalised and split into its words when the index is built, and its chain of parents, its system and its body with it, so that a query splits only the name given and walks no chain. The name given is normalised in one pass into a buffer on the stack, and the edit distance works in three rows of one stack buffer, rented for a longer name.
- **Every candidate, the best first**: within a step, the places the starmap shows first, so that the name of a place the player can see wins, then the closest. When several places share a name ("Nyx Gateway" in Stanton and in Pyro), each comes with its system, so that the answer can tell them apart. `PlaceIndex.Find` returns them all, and `place_named` and `distance_km` take the first.
- **Nothing close enough** gives null, and the answer says the place is not on the charts.
- **The name given** is at most 64 characters, and is used for the match alone: it is never in a result, never logged, and never searches anything but the store.

### Where the Player Is

- **On 4.10**, from two names `CurrentTrip` keeps, and the newer of them wins:
  - **the stop**: the destination of the last jump arrived at, an entity name, which the store maps through its entity names to a place
  - **the start** (`TripNow.Start`): the start of the last route line in the session, a display name (`docs/game-log-travel.md` "The Route Line"). It comes when the player sets a target or asks for its fuel, so it names the place a trip leaves from, as the hangar the player joined at, which no jump has named.
- **Which wins**: an arrival clears the start, so a start that is set is newer than the stop. A start that is set decides alone. When it names no place, the player's place is not known, even with a stop, since the ship has left the stop since then. A newer name that says nothing is better than an older one that may be wrong.
- **One resolver**: `PlaceIndex.PlayerAt` takes the trip's start, stop and target and gives the place, and `NowAdapter` writes it to `now` before each query, so that every query of an exchange's round reads the same place.
- **A start is found** by the exact normalised name ("Finding a Place by Name"), never by the fuzzy steps, since the game writes the name as the starmap shows it (`PlaceIndex.Named`):
  - **A system or a star is no place**. In open space the start names the system (`Nyx System`), and a distance from it means nothing.
  - **A planet, moon, Lagrange point or asteroid field is a place**, and the same-body rule ("Distances") covers what is on it.
  - **A name in two systems** (`Nyx Gateway`) is the one in the system of the trip's target, else of the stop. When neither is known, the place is not known.
  - **A name the store lacks**, as `Stanton System` where the store says `Stanton`, means the place is not known.
- **No name** (no jump and no route yet in the session), or a destination the store doesn't know (a beacon or a nav point), means the player's place is not known. So does a jump made as crew, whose target and route lines only the pilot's log has (#339). `now` then has no place, and the jurisdiction `Game.log` last named still (#188, `docs/voice-llm-views.md` "The Places' Views and Functions").
- **During a jump**, the place is still the one the trip left, until the arrival names the new stop, since no line says the ship is travelling.
- **On 5.0**, `actor.location.hierarchy[]` names the place directly. The Star Citizen 5.0 milestone checks whether it matches the store's names or entity names.

### Distances

- **Straight-line**, in kilometres, between the two places' positions. That is not the quantum route, which goes around bodies, so the answer says "about".
- **Within the player's system only**: the systems are joined by jump points, and a distance across one means nothing. A place's system is the nearest of it and its parents that is a system, else the nearest that is a star.
- **Rounded to two significant figures** in code (780 km, 1,200 km, 1.2 million km), by `Figures.Kilometres` in Voice beside the other spoken figures, so that the LLM rounds nothing (`docs/crew-member-query.md` "The Query"). The store's queries give metres, so that a front end that doesn't speak rounds as it needs.
- **A place on a body's surface turns with it**, so its distance to anything off the body changes by up to the body's diameter. When both places are around the same planet or moon (the `body` of each, the nearest of it and its parents that is a planet or moon, so that a station in orbit counts), the answer gives no figure: `query`'s description and the prompt say to say both are there. Across bodies, the rounding covers it.
- **A place with no position** has no distance (`distance_km` gives null), and so is left out of a nearest query.
- **Between two places** (`distance_km`, #182), two named or one named and where the player is, `(SELECT place FROM now)` (#323), the same rules hold: one system, the same-body rule, two significant figures.

### Nearest With a Service

- **The service** is one of the table's keys. A nearest is a query of `places` filtered on it and ordered by `distance_km` from the player's place, `(SELECT place FROM now)`, with `distance_km > 0`, which leaves out the place itself and every place with no distance, those in other systems among them. `query`'s description gives it whole.
- **Around a named place** (#182) instead of the player's, the same query from that place; and **by kind, or by several services at once** (#186), the same query filtered on the kind, or grouped by place and kept where it has every service given.
- **No place known for the player**, or no such service in the system, gives no row.

### What Is On or Around a Place

- **The places under it** (#187): a filter of `places` on what a place is on (`on_place`), its `body` or its `system`, so that an outpost on a moon is the moon's, and the moon's planet's through its `on_place`. The hierarchy is the game's, quirks included ("What Is Kept").
- **Filtered** by kind and by a service as the query asks, and **bounded** at 20 rows with the count of them all, as every query's result is (`docs/voice-llm-views.md` "The Store's Query").

## The Code

- **`Mags.GameData`** (`src/Backend/Mags.GameData/`, #170): the archive (`P4kArchive`, moved from the bindings tool), CryXmlB, the DataForge database (#171), the object containers, and the extraction (#173, `GameDataExtraction`, which builds the ships, the items and the blueprints too), with the tables from the game's types and amenities to the store's kinds and services (`PlacesExtraction`'s `Kinds` and `Amenities`).
  - It is a library with `IsAotCompatible`, since the command that runs it ships in the executable.
  - It references `Mags.Places` for the store it writes.
  - The JIT bindings tool references it too, instead of keeping its own copy.
- **`Mags.Places`** (`src/Backend/Mags.Places/`): the store's records (`PlaceStore`, `Place`) and the queries (`PlaceIndex`: finding by name, by the exact name alone (`Named`), a place's description, the place an entity name stands for, where the player is (`PlayerAt`), the nearest with a service, one place as seen from another, `Between`, a place with every place under it, `Within`, and the places the starmap shows under one, `Under`), with the services' keys (`Services`). Distances are in metres. It references only `Mags.Core`, and holds no archive code, no SQLite and no spoken rounding, so that what runs all day reads only the store.
- **`Mags.Voice`** rounds a distance for speech (`Figures.Kilometres`), beside its other figures.
- **The executable** holds `GameDataCommand` (#173) and the universe's file (`UniverseFile`, `docs/universe-store.md` "The Universe's File"), and joins the store to the crew member's store (`PlacesAdapter`, `PlaceFunctions`) and to the tray (`PlacesStatus`) in `App`. `Mags.Voice` does not reference the store of places.
- **The tests** build made-up archives, databases, containers and stores, never from the game's bytes (DEV-7).

## Stops Named by the Store

The ledger keeps a stop's name as the game writes it (`docs/ledger-legs.md` "A Stop's Name"), and leaves it so (DATA-10). That is an entity name such as `LOC_RR_S2_L1`, from a jump. For a stop no jump named, it is a display name such as `Levski`, from the route line's start. Where it is shown, it is mapped through the store to the place's name: an entity name through the entity names, a display name by the exact normalised name ("Where the Player Is"):

- **The report** (`mags report`) reads every universe's file in the app's folder, LIVE's first and then by channel (`UniverseFile.Paths`), each once and closed, since the ledger holds every channel's play, and names each route's stops and each unnamed leg's named stop by the first store that knows it.
- **The crew member's store** names the stops through the store the background app has loaded for the game's channel (`HistoryAdapter`, `NowAdapter`, `docs/voice-llm-views.md` "The Ledger's Views"), as does the callout of fuel for the trip.
- **A name no store knows**, as a beacon or a nav point, or any name with no store, is shown as the ledger keeps it. So is a start several places share (`Nyx Gateway`), which is also its own key: the target that would tell them apart is not part of a stop's name.
- **Which start names a stop** is the store's to say (`docs/ledger-legs.md` "A Stop's Name"): the place `PlaceIndex.PlayerAt` finds for the start and the target set from it, when it is a city, a station or an outpost. The report asks the first store that finds the start as a place; the background app, the store it has loaded.
- **`trip_fuel` and the callout of fuel for the trip** take the route's start (`TripNow.Start`) as the stop when no jump has named one in the session, keyed the same way.
- **Two names for one place are one stop**, two entity names or an entity name and a display name: the routes and the fuel a leg usually takes are worked out on the stop's key, the place's key where the store knows the name, else the raw name (`docs/ledger-legs.md` "Routes", #192). The report takes the key from the first store that knows the name, as it takes the name; the background app from the store it has loaded. So a route's figures can change when the store is updated, as the median changes when new legs come in.
- **The code** is `StopNames` in `App`, beside `PlacesStatus`: `Of` and `Through` give a stop's name, `KeyOf` and `KeysThrough` its key, and `NamesStop` and `StartsThrough` whether a start names a stop, which `LedgerLegs.Report` and `LedgerLegs.Usual` take.
