# The Game Log

Which lines of Star Citizen's `Game.log` are reliable enough to use, what each means, and which events the log does not show, so that they wait for telemetry. The app tails the log throughout each run of the game and feeds these lines into the game-state layer ("Tailing", `docs/game.md` "The Game-State Layer"). The ledger takes a session's start and end, from the game's phase, and the zone from it (`docs/brief.md` "The Ledger").

Its parts are documents of their own, so that a task reads only what it needs: the lines worth parsing of the game's phase, zones, the ship, and a death and the respawn in `docs/game-log-lines.md`; and those of quantum travel and contracts, which the ledger reads, in `docs/game-log-travel.md`.

The findings come from the developer's logs on LIVE:

- **A play session on 4.10 (build 13220821)**: loading, joining a server, calling a ship, take-off, landing and leaving the game. It is the main source.
- **A later session on the same build**: a death in a ship and its respawn, and a contract another player shared.
- **Five later sessions on the same build**, with contracts taken, completed and failed: the contract lines ("Contracts" in `docs/game-log-travel.md`), read locally and only as tags, counts and shapes with every value masked.
- **The logs of the builds before it**, for what those sessions did not do: quantum travel (build 13165946), respawning (builds 12519617 to 12660092), and an abandoned contract (up to build 12519617).

CIG changes what the game logs, so each line here and in its parts names the build it was last seen in. A line not seen in the current build is marked as such. The reader has not run on a play session yet (#37).

## The File

- **Where**: `Game.log` in the channel's folder (`docs/game.md` "The Folder and the Channel"), for example `…\StarCitizen\LIVE\Game.log`.
- **A new log at each start**: when the game starts, it moves the previous log to `logbackups\Game Build(<build>) <dd Mon yy> (<HH mm ss>).log` and writes a new `Game.log`. The new log's first line names the file it will be moved to, with the game's start in local time:

  ```text
  <2026-01-01T12:00:00.000Z> BackupNameAttachment=" Build(13220821) 01 Jan 26 (13 00 00)"  -- used by backup system
  ```

- **A line** is a timestamp in UTC with milliseconds, then usually a level and a tag, the message, and the teams that own it:

  ```text
  <2026-01-01T12:00:45.000Z> [Notice] <Join PU> address[<ip>] port[<port>] shard[<shard>] locationId[<id>] [Team_GameServices][GIM][Matchmaking]
  ```

  Some lines have no level or tag (`[CSessionManager::OnClientSpawned] Spawned!`). A message with a line break goes on in the next line, with the same timestamp. About 2 % of the lines, in dumps, have no timestamp.
- **Encoding**: ASCII without a byte-order mark. Lines end in CRLF, a few in LF alone.
- **Size**: a 23-minute session wrote 1.4 MB in 8,900 lines. Nearly all of them are noise for the app (see "Lines Not to Parse").
- **The build**: the first line's `Build(<n>)` is the build number, kept by the ledger when it is only digits (`BuildNamedLine.Build`).
- **Matching**: a line is matched by its tag and the fixed text of its message, never by its position or by the team suffix, so that a reordered or extended line still matches.

## Tailing

The code is in `src/Quartermaster.Game.GameLog/`, a project of its own that references only `Quartermaster.Core`, never the telemetry (`docs/app-wiring.md` "The Projects"): `GameLogParser` reads one line, `GameLogReader` the bytes the file gained, and `GameLogSource` feeds the layer.

- **An event** (`GameLogEvent`) is a union of nine cases, each with the line's time. The eight kinds that carry a value the app keeps have a case each, naming it: `BuildNamedLine.Build`, `InGameLine.Place`, `JurisdictionEnteredLine.Jurisdiction`, `QuantumTargetedLine.Destination`, `RouteCalculatedLine.Start`, and the contract lines' `ContractAcceptedLine`, `ContractEndedLine` and `ObjectiveMarkedLine` ("Contracts" in `docs/game-log-travel.md`), each value null when it is not what it should be. Every other kind is a `MarkerLine`, which carries only its `GameLogKind`, so that no kind holds a value it has no use for. `Kind` and `Time` read the same from any case.

- **The read is a scheduler job**, `Game.log read`, every second. It is on while the game runs and its folder is known, so that every session is read whole. It reads `Game.log` in the folder of `GameDetection.Install`. `GameLogSource.Update()` is called at each start and stop of the game (the detection's `Changed`).
- **Only what the file gained**: the reader keeps its offset, and the start of a line whose end is not yet written, which it gives whole at the next read, since the game may still be writing it. `GameLogSource.Stop()`, at the app's shutdown, reads once more and then hands out a final line that has no line end too (`GameLogReader.Flush`), since the game wrote it and no later read will come. The file is opened read-only with `File.OpenHandle`, shared for read, write and delete with the game, so that its writes and its moving of the log are never blocked (GAME-3), and read by position with `RandomAccess`, in chunks of 64 KiB.
- **No allocation for a line**: the reader scans each chunk's bytes once for line ends. A line wholly inside a chunk is decoded straight from it; only a line begun in an earlier chunk, or not yet ended, is copied into the carry. Each line is decoded and checked as UTF-8 in one pass into a reused buffer, its trailing `\r`s trimmed, and handed on as a `ReadOnlySpan<char>` that is valid only during the call. After a long line, the carry and the buffer shrink back to a chunk's size.
- **Parsed as it is read**: `GameLogSource` parses and counts each line as the reader hands it on, and keeps only the events, so that a line that matches nothing, nearly every line, is never a `string`. `GameLogParser.Parse` says what each line is: an event, of no known kind, or without a time. One `SearchValues<string>` over the first marker of each kind rejects most lines in one pass, and the time is parsed, with `TryParseExact`, only after a kind matched. So a line whose `<…>` at its start is not a time counts as of no known kind when it matches nothing, and as without a time when it matches.
- **Each value takes the time of its line**, so that a press made between two reads, whose assumed state has a later time, is not overwritten.
- **A new log**: at each start of the game (`GameDetection.StartedAt`) the reader starts at the file's start again, and a line older than the start belongs to an earlier run, so that the old log, which the game moves only some seconds after it starts, feeds nothing. A file shorter than the offset, or whose first 64 bytes changed, is a new log too, and is read from its start (GAME-9). The first line names the build and the game's start, so that it differs from one log to the next. A new log, whether a new run or one the reader finds, resets only where the reader has read to and what it carries, never its count of dropped lines.
- **Bounds**: a line longer than 1 MiB (`GameLogReader.LongestLine`), or one that is not valid UTF-8, is dropped, since no line worth parsing is near either (GAME-8).
- **Telemetry first** (ADR 0003): a signal telemetry claims is left to it, so that the log changes no ship signal while the stream shows it. The signals no stream field feeds, `game_status`'s phase, the zones and quantum travel, are the log's alone.
- **Every line goes out once**: a read collects the events and hands them out after the file is closed, so that only the file's I/O counts as a log that can't be read. Each subscriber to `GameLogSource.EventRead` (the recorder's adapter, `docs/app-wiring.md` "The Wiring") is called in turn, and one that fails is logged as an error and leaves the others and the next line as they were.
- **Personal data**: a line is never copied to the app's log. A log that can't be read is one warning, with the error's type, until a read succeeds.
- **Counted** (GAME-10): `GameLogSource.Counts` holds how many of the run's lines were events, of no known kind, without a time, or dropped by the bounds, and how many of the events were zone crossings ("Zones" in `docs/game-log-lines.md`), so that a game in a language whose notices the parser doesn't know shows as none. The app's log gets them, as counts only, at each new run of the game and at the app's shutdown, so that a patch that changes the log shows as a rise in lines of no known kind. The reader's count of dropped lines only grows over its life, and the source takes what it gained since the counts were last logged, so that the count is never lost or negative.

## Lines Found, Not Parsed

Lines that give a fact the crew member needs (`docs/crew-member-facts.md` "The Facts and Their Sources"), found in a survey of the developer's 4.10 logs (#363, #366), read on the PC as tags, counts and shapes with every value masked. Nothing parses them yet. Which are taken, and what of each is kept, is below the samples (#370). The ledger's records for them, each field named with its feature (DATA-3), are `docs/ledger.md` "The Log's Other Records"; the crime stat raised and the wounds are held in memory only, never in the ledger.

| Pattern | What it gives | Seen |
|---|---|---|
| `<CEntityComponentShopUIProvider::SendShopBuyRequest> Sending SShopBuyRequest - playerId[…] shopId[…] shopName[…] kioskId[…] client_price[…] itemClassGUID[…] itemName[…] quantity[…]`, and `<CEntityComponentShoppingProvider::SendStandardItemBuyRequest>` of the same shape with `currencyType[UEC]` | A purchase: the shop's internal name, a price (a decimal), the item's class name and GUID, and the quantity. Whether the price is the unit's or the whole purchase's is not known. `RmShopFlowResponse` with `result[Success]` follows each. | 29 |
| `Added notification "Received Blueprint: <item>: "` | A blueprint received, by its item's display name, with the empty mission ID | 8 |
| `<Vehicle Destroyed> Vehicle '<name>' […] class '<class>' (owner player […], driver […]) destroyed: reason [<reason>] level [<n>] -> [<n>] flags […] killer '<name>' […]` | A ship destroyed: its class, the reason (`Combat`, `Collision`, `SelfDestruct`, `BoundaryViolation`, `ShipItemCritical`) and the killer's name. It comes for every ship destroyed near the player, so the player's own is known only by its owner's ID. It never names the killer's ship. | 209 |
| `<Claim request sent> Sending claim request […] to server for …`, then `<RmTokenResponseClaim> Received claim response […] from server, result: Success` | A claim made, with no ship or price | 2 |
| `Added notification "CrimeStat Rating Increased…"`, `"Bleeding…"`, `"Incapacitated…"` | The crime stat raised, without its level, and the player bleeding or downed. Whether the last two are states or the game's hints is not known. | 4, 2, 2 |
| `Added notification "You have joined channel '<ship> : <handle>'."`, `"You have left the channel '…'."` | A voice channel, named after a ship and a player's handle | 47, 13 |
| `<VehicleListQuery> Fetching vehicle list for … completed. Retrieved <n> entitlements out of <n> vehicules.` | How many ships the player has, at a ship terminal, never which | 139 |

Samples, made up in the shapes of build 13220821:

```text
<2026-01-01T12:30:00.000Z> [Notice] <CEntityComponentShopUIProvider::SendShopBuyRequest> Sending SShopBuyRequest - playerId[<geid>] shopId[<id>] shopName[Example_Shop_Station_Name] kioskId[<id>] client_price[1234.500000] itemClassGUID[<guid>] itemName[example_item_class_01] quantity[1]  [Team_CoreGameplayFeatures][Shops][UI]
<2026-01-01T12:31:00.000Z> [Notice] <SHUDEvent_OnNotification> Added notification "Received Blueprint: Example Item Name: " [5] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]
<2026-01-01T12:32:00.000Z> [Notice] <Vehicle Destroyed> Vehicle '<ship>_<id>' [<id>] class '<ship>' (owner player [<geid>], driver [<geid>]) destroyed: reason [Combat] level [0] -> [2] flags [<n>] killer '<name>' [<id>] authority [<n>] [Team_VehicleFeatures][Vehicle]
```

What is taken (#370). Each value comes only from its named place in its line and is checked as ADR 0022 checks the contract lines: a name only of letters, digits and `_`, a display name with no control character, a price as a decimal and a quantity as a whole number, each at most 80 characters, or it is dropped.

- **A purchase**: the shop's name (`shopName`), the item's class name (`itemName`, which names its record in the archive, `docs/game-data.md`), the quantity and `client_price`, kept only once `RmShopFlowResponse` with `result[Success]` follows. Whether `client_price` is the unit's or the whole purchase's is worked out for each purchase at the ledger's load, against the balance change beside it, and with neither reading matching the purchase has no price (`docs/ledger.md` "A Purchase's Price").
- **A blueprint received**: the item's display name.
- **A ship destroyed**, in two cases, each as a moment with the ship's class and the reason:
  - the player's own ship lost, known by the owner's ID matching the player's;
  - a ship the player destroyed, known by the killer matching the player.
  Any other ship's line is dropped. Never the instance name, an ID, the level, the owner, the driver or the killer's name.
- **A claim**: that a claim was made, once `RmTokenResponseClaim` answers `Success`, so that the balance change after it is marked as the claim.
- **The crime stat raised, bleeding and incapacitated**: each as a moment, with nothing of its text, held in memory for `player_now` and never kept (`docs/ledger.md` "What Is Never Kept"). Bleeding and incapacitated are health (DATA-23).
- **Not taken**: the voice channel, since it names another player and serves no scenario. The ship count at a terminal was not part of #370 and stays unparsed.

- **Personal data**: the purchase and the claim hold the player's ID, the ship destroyed its owner's and driver's IDs and the killer's name, which may be another player's handle, and the voice channel a player's handle. So each is read only from its named place, as every line is ("Personal Data").
- **The player's own ID** is the `geid` of `<AccountLoginCharacterStatus_Character>`, which comes once in each log, before `<Join PU>`. The parser holds it in memory for this run of the game, and compares it with a ship destroyed's owner's ID and its killer's ID, so that an event carries only whether the ship was the player's or the player's kill. It is never kept, put into an event or written to the app's log (DATA-4, DATA-5). The handle is not needed and never read: a killer's ID has the shape of an owner's. A ship destroyed before the login line is read is dropped; the log is read again from its start after a restart, so the line is read again.
- **What the survey showed** (13 of the developer's logs on build 13220821, counts only): the login line in every log that joined a server, its `geid` the player's ID of every purchase and every `<EndMission>`; one `<Vehicle Destroyed>` line for each ship, all at `level [0] -> [2]`, every killer's ID a number; of 260 lines, 5 had the player as owner (4 of them the killer too: self-destructs and collisions) and 58 the player as killer only. No claim line was in them.
- **Not found**: a sale, reputation, a refinery job, a crafting job, the contents of the player's ships, hangar or inventory by name, and other players' presence.

## Lines Not to Parse

Each looks useful and is not:

- **`<UpdateNotificationItem>`**: repeats each notification (`Next`, `StartFade`, `Remove`). The `Added notification` line is the event.
- **`<Local Route Guard - Server Rerouted>` and `<Failed to get starmap route data!>`**: about 150 a session, logged for every ship that streams in nearby, the player's or not.
- **`<ATC_Reset_VehiclesBeingStoredCleared>` and `<LandingArea_UnregisterFromExternalSystems_StowingVehicle>`**: logged for every ship and hangar that streams in or out.
- **`<Update Inventory Location>`**: the player's location as numbers, logged at some moves and not others (once in the 23-minute session, at each jump in another).
- **`<Adding non kept item [CSCActorCorpseUtils::…]>`**: a corpse's items. It came before most respawns, but also with no respawn after it, and some respawns had none.
- **`<Vehicle Destroyed>`, for the death**: it came with the death, but a ship can be destroyed with nobody aboard, so the death's notice is the line that says the player died. What it gives of a ship's loss is in "Lines Found, Not Parsed".
- **`<Player entered carriage>`, `Logged a start of a status effect!`**: about other players.
- **`<SCItemVehicleLandingGearSystem::OnEngineStateChange()>`**: seen once, as a failure, in all the logs.

## What the Log Does Not Show

These come from telemetry where its stream shows them (`docs/telemetry-stream.md` "What the Stream Holds"), and otherwise stay assumed state:

- **The landing gear**: the session raised and lowered it, and no line shows it.
- **Power, engines, shields, weapons, lights, doors, flight modes (decoupled, VTOL, cruise)**: no line in any log.
- **Taking the pilot's seat**: only leaving it is logged, so "is piloting" cannot be a signal.
- **Quantum travel's spool, start and cancel**: only the target and the arrival are logged.
- **Take-off and landing**: one notification covers both, and nothing says whether the ship is on the ground.
- **The death's cause**: the notice says only that the player died, not how, and nothing else in the log says the player is dead.
- **Where the player is, by name, at every moment**: the log gives location numbers. The spawn place (`Nyx`, `pu`) in the loading-screen line names a system or the universe. The route line's start ("The Route Line" in `docs/game-log-travel.md`) names a place, but only when the player sets a target or asks for its fuel. So between those moments, and after a jump made as crew, no line says where the player is.

## Personal Data

The log holds the player's handle, their account and character IDs (GEID), other players' handles, server addresses, session and shard IDs, the PC's name and Windows user, and the times of play (`docs/brief.md` "Personal Data"). So:

- **The handle is in far more lines than `Player[…]`**: in `<EndMission>` and `<CommsNotifications>` beside the values ADR 0022 keeps, in the inventory, connection and objective-marker lines, in repeated error lines (`[SPAM <n>]`) and quantum travel's errors (`<Trying to QT when not in Idle>`), and in lines with no tag at all. Another player's handle can be in a notification's text (`Quantum Travel Calibration Started By <handle>`). So a value is taken only from its named place in a line, never by searching a line for text, and a real log is read only on the PC, as tags, counts or shapes with every value masked, never as its lines.
- **The app never writes a log line to its own log**, only the event it found, so that the app's log holds no personal data (DATA-5).
- **The parser keeps values only from these lines**: one each from the build, the place of a loading screen, a jurisdiction's name, a quantum target's destination and a route's start, never the route's destination. A value with a control character, or longer than 80 characters, is dropped, and so is a destination that is only digits, an entity ID ("Quantum Travel" in `docs/game-log-travel.md`).
- **From the contract lines** ("Contracts" in `docs/game-log-travel.md`), only: the contract's ID, as a GUID and not the empty one; the end's kind, from a fixed set; the definition, only of letters, digits and `_`, at most 80 characters; and the definition's ID, as a GUID. These IDs name what the game defines, not the player (ADR 0022, ADR 0029). The accept's title is read too, as a name, but only to match 5.0's tracked contract in memory, and is never written, logged or sent. The handle and the player's ID beside them in `<EndMission>` are never read.
- **No other ID, address or handle is kept** (DATA-4).
- **Tests use made-up lines** in the shapes above, with made-up times, never lines from a real log (DEV-7).
- **No log is committed.**
