# Shape the Store as Tables by Kind of Knowledge, Each Filled by an Adapter

## Status

Proposed.

## Context

The crew member knows five kinds of things: the universe, what the player has, what they want, what is happening now and the history (`docs/crew-member.md` "The Five Kinds of Knowledge"). Each kind has its own sources and its own freshness (`docs/crew-member.md` "The Facts and Their Sources"): per patch from the archive, daily from UEX, as told by the player, live from the game, and at each load from the ledger.

Today the ledger is shaped by the telemetry API, and what the app knows now is spread over eight holders in memory (`docs/crew-member.md` "What the App Knows Now"). A store shaped by any one source would repeat that.

Some of it is decided already:

- the ledger's raw events are its truth, in an append-only file loaded whole (ADR 0009);
- the ledger takes its input from adapters, so that it depends on no source (ADR 0010);
- the places are built by each player from their own archive, once per patch (ADR 0018);
- prices and shops come from UEX as whole tables, kept where the store's design says (ADR 0023).

The task was #367. ADR 0025 has the LLM query the store in SQL, which waits on #380.

## Decision

**The store is a set of SQLite tables in five schemas, one for each kind of knowledge, each filled by an adapter from its sources into the store's own model. Only the universe is a file of its own; the rest is built in memory from the files the app already keeps and the state it already holds.**

- **`universe`**: one database file for each channel, built by the extraction from the player's own `Data.p4k` once per patch under ADR 0018's rules (built on the PC, never committed or shipped), with the places among its tables. UEX's tables are a second file, written whole by the daily download with each table's time (ADR 0023). The app reads each file whole into memory (`sqlite3_deserialize`) and leaves it closed, and reads it again when its last-write time changes, as it reads the places' store today (`docs/locations.md` "The Store"). So no handle of the app's stops an update or the download from replacing a file, and a query never reads a file half written.
- **`has`** and **`wants`**: built in memory from the crew member's notebook (ADR 0028), and from the ledger's raw events that show what the player has (a blueprint received, a purchase, #370). Each row says where it came from (`told` or `seen`) and when.
- **`history`**: the model the ledger derives at load (sessions, runs, entries, legs, contracts, running costs), as tables in memory. The raw events stay as they are in the ledger's file, and stay its truth (ADR 0009). The tables are built again when the ledger has changed since the last build, before a query reads them.
- **`now`**: a snapshot of the holders in memory (the game-state layer, `CurrentTrip`, `ContractsNow`), written on the dispatcher just before a query runs, and never kept.
- **One writer, one reader.** Each schema is an in-memory database of SQLite's `memdb` kind, which the connections of one process share. The app fills them through a connection of its own, on the dispatcher, and the LLM's queries read them through another, opened read-only (ADR 0025), so that the reader can't write whatever its query says.
- **Adapters**, in `App` as ADR 0010's are, each map one source into the store's tables and hold no logic of the store's. A new source, such as the 5.0 stream or UEX, changes only its adapter.
- **The game's own keys join the kinds**: a ship's class name, as the stream and the purchase line give it; an item's record name; a place's key in the store; a contract's ID; a faction's record. A display name is a column, never a key.
- **The player's data is never written to disk by the store.** The schemas that hold it are in memory, and so is SQLite's temporary storage. Only the ledger's file and the notebook's file hold it, as today.
- **Loaded with voice**, whose answers are its only reader besides the goals' watch (`docs/crew-member.md` "Watching"), and freed when voice is switched off.

## Alternatives

- **One database file for everything**, the player's data included. Not chosen: the history kept on disk would be a second truth beside the ledger's file, the player's data would sit in a binary file they can't read, and the file would need migrating as the model grows.
- **The ledger itself in SQLite**, superseding ADR 0009. Not chosen: ADR 0009's reasons hold for the raw events, and the derived model is cheap to build in memory.
- **The universe as JSON**, loaded into memory at each switch-on, as the places' store is. Not chosen: about ten times the places' data to parse and insert at every switch-on, for a store that doesn't change between patches. A database file is read into memory as it is.
- **The universe's file opened in place**, read-only and immutable. Not chosen: it would save its size in memory, but on Windows the open file can't be replaced by an update or the daily download while voice is on.
- **The holders as they are**, with a tool for each. Not chosen: it is how the app stands now.

## Consequences

- A question can join the kinds, since they share the game's keys.
- The extraction grows from the places to ships, items, blueprints, contracts and mining, about 3.2 s from opening the archive (`docs/game-data.md` "A Measure of the Whole").
- The places' JSON store is replaced by the universe's file when the implementation moves the place tools to it. ADR 0018 holds; `docs/locations.md` "The Store" changes.
- The ledger's derivation gains rows for the `history` tables, beside the reports it already computes.
- A source's change stays in its adapter, as ADR 0010 holds for the ledger.
- The `now` snapshot is a few rows, written before each query, so that it is never stale and never kept.
- While voice is on, the universe's files cost their size in memory, a few megabytes by the probes' measure of the data (`docs/game-data.md` "A Measure of the Whole"), measured when the extraction is built.
