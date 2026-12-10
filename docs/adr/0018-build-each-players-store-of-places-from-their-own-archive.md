# Build Each Player's Store of Places From Their Own Archive

## Status

Folded into docs/locations.md "The Store" and docs/brief.md "Decided", 2026-12-10.

## Context

The LLM is to answer where a place is and the nearest place with a service ("where is Shepherd's Rest", "where's the nearest repair"). It must answer from the game's data, not from the model's memory, so that every fact and figure it says is one the code found (`CLAUDE.md` "Ground Rules", CLOUD-10). The task was #167, and its probe of LIVE 4.10 is in `docs/locations.md` "What the Probe Showed":

- The places, their kinds, parents and services are in the DataForge database `Data\Game2.dcb` (341 MB), a binary format the repo can't read yet.
- Their positions are in the systems' object containers (`.socpak`), linked to the database by GUID.
- An extraction takes about 3 s, and peaks at about 0.5 GB while it reads the database whole.

ADR 0006 has the developer extract the default bindings and commit the table, so that the app reads no archive at run time. Its alternatives note that the app extracting from the player's own archive "may suit publishing", where players run other patches.

The developer decided three things for the places, in the session that wrote #167:

- Each player builds the data from their own `Data.p4k`, once per Star Citizen patch, and the app tells them when.
- The app answers every question from that data, and never queries the archive per request.
- The data is never committed to GitHub and never shipped to players.

The developer also suggested that the extractor be an assembly of its own.

## Decision

**Each player builds a store of places from their own `Data.p4k` with `quartermaster places update`, once per patch. The app answers only from that store, and never opens the archive while it runs. Nothing extracted is committed or shipped.**

- **The command** is a console command of the one executable (ADR 0007), run by the player, or from the tray's "Update places" when the app says the store doesn't match the game's build. It is a short-lived process, so that the background app never holds the archive or its 0.5 GB peak.
- **The store** is a JSON file per channel in the app's folder, `places\<CHANNEL>.json`, stamped with the build it came from (`build_manifest.id`'s `RequestedP4ChangeNum`, the number `Game.log` names). The background app loads it when voice is switched on, and again when it changes.
- **Telling the player**: at each game start, the store's build is compared with the build `Game.log` names. A mismatch, or no store, is a note in the tray with the menu item to update. A stale store still answers, with a note that it is from an older patch.
- **Two new projects**, so that the archive code ships but never runs in the background app:
  - **`Quartermaster.GameData`**: the archive reader, moved from the bindings tool; CryXmlB; the DataForge database; the object containers; and the extraction. A library with `IsAotCompatible`. It references `Quartermaster.Places` for the store it writes. The JIT bindings tool references it instead of keeping its own copy.
  - **`Quartermaster.Places`**: the store's records, its file and the queries. It references only `Quartermaster.Core`, and holds no archive code.
- **The DataForge reader is the repo's own code**, with no package. The format is small enough to read in a few hundred lines, as the probe did. The reader checks the format's version and that the data ends at the file's end, so that a patch that changes the format fails loudly.
- **Nothing from the game's files is committed for the places**: the tests build made-up archives, databases, containers and stores (DEV-7).
- **ADR 0006 stands for the bindings.** Whether they should follow this route is #168.

## Alternatives

- **The developer extracts, and the table is committed and compiled in**, as for the bindings. Not chosen by the developer: it ships CIG's data in the executable and in a public repo, and it matches only the developer's patch.
- **Read the archive when a question comes.** Not chosen by the developer: it reads and decompresses 341 MB, takes seconds and half a gigabyte, and puts the archive code on the path of every answer.
- **One assembly for the extractor and the store.** Not chosen: the store's queries would then link the archive code into what the background app calls, and nothing would show that it never opens the archive.
- **A package for DataForge.** Not chosen: a package is the developer's decision, none in the repo's reach is known to build under NativeAOT, and the format the app needs is small.
- **A community dataset or API of places.** Not chosen: an outside service and its terms, a key, and data that may not match the player's build.

## Consequences

- An answer matches the build the player plays, and the repo and the executable hold no data from the game's files for the places.
- A player has one step after each patch, and the app says when. Until they take it, the answers come from the older patch, and say so.
- The executable grows by the archive and DataForge readers. They run only in the command's process.
- A patch that changes the database's format, the containers' layout, or the starmap's records breaks the extraction, not the app. The command fails with a message, the store stays as it was, and the reader is fixed.
- Reading the game's archive on the player's PC joins what CIG's support is asked before publishing (`docs/security/the-game.md` "CIG's Terms").
