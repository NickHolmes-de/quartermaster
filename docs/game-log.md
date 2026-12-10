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

The code is in `src/Backend/Mags.Game.GameLog/`, a project of its own that references only `Mags.Core`, never the telemetry (`docs/app-wiring.md` "The Projects"): `GameLogParser` reads one line, `GameLogReader` the bytes the file gained, and `GameLogSource` feeds the layer.

- **An event** (`GameLogEvent`) is a union of thirteen cases, each with the line's time. The twelve kinds that carry a value the app keeps have a case each, naming it: `BuildNamedLine.Build`, `InGameLine.Place`, `JurisdictionEnteredLine.Jurisdiction`, `QuantumTargetedLine.Destination`, `RouteCalculatedLine.Start`, the contract lines' `ContractAcceptedLine`, `ContractEndedLine` and `ObjectiveMarkedLine` ("Contracts" in `docs/game-log-travel.md`), and `PurchasedLine`, `BlueprintReceivedLine`, `ShipLostLine` and `ShipKilledLine` ("The Crew Member's Lines"), each value null when it is not what it should be. Every other kind is a `MarkerLine`, which carries only its `GameLogKind`, so that no kind holds a value it has no use for. `Kind` and `Time` read the same from any case.

- **The read is a scheduler job**, `Game.log read`, every second. It is on while the game runs and its folder is known, so that every session is read whole. It reads `Game.log` in the folder of `GameDetection.Install`. `GameLogSource.Update()` is called at each start and stop of the game (the detection's `Changed`).
- **Only what the file gained**: the reader keeps its offset, and the start of a line whose end is not yet written, which it gives whole at the next read, since the game may still be writing it. `GameLogSource.Stop()`, at the app's shutdown, reads once more and then hands out a final line that has no line end too (`GameLogReader.Flush`), since the game wrote it and no later read will come. The file is opened read-only with `File.OpenHandle`, shared for read, write and delete with the game, so that its writes and its moving of the log are never blocked (GAME-3), and read by position with `RandomAccess`, in chunks of 64 KiB.
- **No allocation for a line**: the reader scans each chunk's bytes once for line ends. A line wholly inside a chunk is decoded straight from it; only a line begun in an earlier chunk, or not yet ended, is copied into the carry. Each line is decoded and checked as UTF-8 in one pass into a reused buffer, its trailing `\r`s trimmed, and handed on as a `ReadOnlySpan<char>` that is valid only during the call. After a long line, the carry and the buffer shrink back to a chunk's size.
- **Parsed as it is read**: `GameLogSource` parses and counts each line as the reader hands it on, and keeps only the events, so that a line that matches nothing, nearly every line, is never a `string`. `GameLogParser.Parse` says what each line is: an event, a line of a known kind that gives no event of its own (a request awaiting its answer, the login line and others, "The Crew Member's Lines"), of no known kind, or without a time. The parser holds a request until its answer, and the player's ID, so `GameLogSource` keeps one parser and resets it at each new run of the game. One `SearchValues<string>` over the first marker of each kind rejects most lines in one pass, and the time is parsed, with `TryParseExact`, only after a kind matched. So a line whose `<…>` at its start is not a time counts as of no known kind when it matches nothing, and as without a time when it matches.
- **Each value takes the time of its line**, so that a press made between two reads, whose assumed state has a later time, is not overwritten.
- **A new log**: at each start of the game (`GameDetection.StartedAt`) the reader starts at the file's start again, and a line older than the start belongs to an earlier run, so that the old log, which the game moves only some seconds after it starts, feeds nothing. A file shorter than the offset, or whose first 64 bytes changed, is a new log too, and is read from its start (GAME-9). The first line names the build and the game's start, so that it differs from one log to the next. A new log, whether a new run or one the reader finds, resets only where the reader has read to and what it carries, never its count of dropped lines.
- **Bounds**: a line longer than 1 MiB (`GameLogReader.LongestLine`), or one that is not valid UTF-8, is dropped, since no line worth parsing is near either (GAME-8).
- **Telemetry first** (`docs/game.md` "The Game-State Layer"): a signal telemetry claims is left to it, so that the log changes no ship signal while the stream shows it. The signals no stream field feeds, `game_status`'s phase, the zones and quantum travel, are the log's alone.
- **Every line goes out once**: a read collects the events and hands them out after the file is closed, so that only the file's I/O counts as a log that can't be read. Each subscriber to `GameLogSource.EventRead` (the recorder's adapter, `docs/app-wiring.md` "The Wiring") is called in turn, and one that fails is logged as an error and leaves the others and the next line as they were.
- **Personal data**: a line is never copied to the app's log. A log that can't be read is one warning, with the error's type, until a read succeeds.
- **Counted** (GAME-10): `GameLogSource.Counts` holds how many of the run's lines were events (a line of a known kind that gives no event of its own counted as one), of no known kind, without a time, or dropped by the bounds, and how many of the events were zone crossings ("Zones" in `docs/game-log-lines.md`), so that a game in a language whose notices the parser doesn't know shows as none. The app's log gets them, as counts only, at each new run of the game and at the app's shutdown, so that a patch that changes the log shows as a rise in lines of no known kind. The reader's count of dropped lines only grows over its life, and the source takes what it gained since the counts were last logged, so that the count is never lost or negative.

## The Crew Member's Lines

Lines that give a fact the crew member needs (`docs/crew-member-facts.md` "The Facts and Their Sources"), found in a survey of the developer's 4.10 logs (#363, #366) and taken by #370. Each value comes only from its named place in its line and is checked as the contract lines are ("Personal Data"), or it is null. The ledger's records for them, each field named with its feature (DATA-3), are `docs/ledger.md` "The Log's Other Records"; the crime stat raised and the wounds are held in memory only, never in the ledger.

| Pattern | What it gives |
|---|---|
| `<CEntityComponentShopUIProvider::SendShopBuyRequest> Sending SShopBuyRequest - playerId[…] shopId[…] shopName[…] kioskId[…] client_price[…] itemClassGUID[…] itemName[…] quantity[…]`, and `<CEntityComponentShoppingProvider::SendStandardItemBuyRequest>` of the same shape with `currencyType[UEC]` | A purchase's request: the shop's internal name, the price the client sent, the item's class name and the quantity |
| `<CEntityComponentShopUIProvider::RmShopFlowResponse> Received ShopFlowResponse - playerId[…] shopId[…] shopName[…] kioskId[…] kioskState[…] result[<result>] type[<Buying or Selling>]`, and `<CEntityComponentShoppingProvider::RmShopFlowResponse> Shop Flow Response - playerId[…] result[<result>]` | The shop's answer: `Success`, `WaitingForPendingResult`, which the answer follows, or a failure (`TransactionServiceError`, `TimedOut`, `InventoryItemFail`) |
| `Added notification "Received Blueprint: <item>: "` | A blueprint received, by its item's display name, with the empty mission ID |
| `<Claim request sent> Sending claim request […] to server for …`, then `<RmTokenResponseClaim> Received claim response […] from server, result: Success` | A claim made, with no ship or price |
| `<AccountLoginCharacterStatus_Character> Character: createdAt <n> - updatedAt <n> - geid <geid> - accountId <id> - name <handle> - state <state>` | The player's own ID, once in each log before `<Join PU>` |
| `<Vehicle Destroyed> Vehicle '<name>' […] class '<class>' (owner player […], driver […]) destroyed: reason [<reason>] level [<n>] -> [<n>] flags […] killer '<name>' […]` | A ship destroyed: its class, the reason (`Combat`, `Collision`, `SelfDestruct`, `GameRules`, `BoundaryViolation`, `ShipItemCritical`), and its owner's and killer's IDs. It comes for every ship destroyed near the player, so the player's own is known only by its owner's ID. It never names the killer's ship. |
| `Added notification "CrimeStat Rating Increased: "`, `"Bleeding: <hint>"`, `"Incapacitated: <hint>"` | The crime stat raised, without its level, and the player bleeding or downed. Whether the last two are states or the game's hints is not known. |

Samples, made up in the shapes of build 13220821:

```text
<2026-01-01T12:30:00.000Z> [Notice] <CEntityComponentShopUIProvider::SendShopBuyRequest> Sending SShopBuyRequest - playerId[<geid>] shopId[<id>] shopName[Example_Shop_Station-Name] kioskId[<id>] client_price[1234.500000] itemClassGUID[<guid>] itemName[example_item_class_01] quantity[1]  [Team_CoreGameplayFeatures][Shops][UI]
<2026-01-01T12:30:01.000Z> [Notice] <CEntityComponentShopUIProvider::RmShopFlowResponse> Received ShopFlowResponse - playerId[<geid>] shopId[<id>] shopName[Example_Shop_Station-Name] kioskId[<id>] kioskState[<state>] result[Success] type[Buying] [Team_CoreGameplayFeatures][Shops][UI]
<2026-01-01T12:31:00.000Z> [Notice] <SHUDEvent_OnNotification> Added notification "Received Blueprint: Example Item Name: " [5] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]
<2026-01-01T12:32:00.000Z> [Notice] <Vehicle Destroyed> Vehicle '<ship>_<id>' [<id>] class '<ship>' (owner player [<geid>], driver [<geid>]) destroyed: reason [Combat] level [0] -> [2] flags [<n>] killer '<name>' [<id>] authority [<n>] [Team_VehicleFeatures][Vehicle]
```

- **A purchase** is a request and the shop's answer, and `PurchasedLine` has the answer's time. The request gives the shop's name (`shopName`: letters, digits, `_` and `-`, since the `-` is in more than a quarter of the names), the item's class name (`itemName`: letters, digits and `_`, which names its record in the archive, `docs/game-data.md`), each at most 80 characters, the quantity (a whole number above 0) and `client_price` (a decimal with no sign or exponent). Its player's, shop's and kiosk's IDs and the item's GUID are never read.
- **The answer**: the parser holds the request until the shop answers. An answer from the other provider than the request's (the shopping provider's has no `type[…]`), one with `type[Selling]`, which is a sale's, and one with `result[WaitingForPendingResult]`, which the answer follows, each leave the request held. Any other answer ends it, and only `result[Success]` within 30 s of the request (`GameLogParser.AnswerWindow`) makes the purchase. A new request replaces one held, and is never queued behind it: of the developer's 526 purchases on build 13220821, read as results and times only, the answer came within 5 s of each, 4 had no answer at all, and none was sent before the one before it was answered, so that a queue would pair an unanswered request with the next one's answer. A request older than the run's start, read again from the old log, is never held.
- **The price**: whether `client_price` is the unit's or the whole purchase's is worked out for each purchase at the ledger's load, against the balance change beside it, and with neither reading matching the purchase has no price (`docs/ledger.md` "A Purchase's Price").
- **A blueprint received**: the item's display name, the notification's text up to the `: " [` that ends it, with no control character and at most 80 characters (`BlueprintReceivedLine`).
- **A claim** is a request and its answer too: `<Claim request sent>` is held until `<RmTokenResponseClaim>`, and `result: Success` within 30 s makes `Claimed`, a marker with no value, so that the balance change after it is marked as the claim. The claim's request ID and what it is for are never read. These lines are in the PTU logs of builds 13284307 and later, and in no LIVE log of build 13220821, which logs a claim only as `<CWallet::ProcessClaimToNextStep>` lines that come in their hundreds and are not parsed; so on that build no claim is seen.
- **The player's own ID** is the `geid` of `<AccountLoginCharacterStatus_Character>`, digits and not 0. The parser holds it in memory for this run of the game, and compares it with a ship destroyed's owner's ID and its killer's ID, so that an event carries only whether the ship was the player's or the player's kill. It is never kept, put into an event or written to the app's log (DATA-4, DATA-5). The handle is not needed and never read: a killer's ID has the shape of an owner's. The login line gives no event of its own. It is taken whatever its time, since the run's start can be later than the log's first lines (when the process's start can't be read), and a new log's own login line replaces an old one's; only a valid ID replaces the one held, and a new run forgets it.
- **A ship destroyed**, in two cases, each as a moment with the ship's class (letters, digits and `_`, at most 80 characters) and the reason (only letters), each null when it is not what it should be:
  - the player's own ship lost (`ShipLostLine`), known by the owner's ID matching the player's, whatever its killer, so that a self-destruct or a collision is a loss and never a kill;
  - a ship the player destroyed (`ShipKilledLine`), known by the killer's ID matching the player's. The ID is the `[…]` just before the line's last ` authority [`, read back from it, so that the killer's name, which another player chooses, can't stand in for it.
  Any other ship's line, any before the login line was read, and any whose level stops short of 2 gives no event, so that a soft death and the destruction after it would never be two; every line in the developer's logs went from `level [0]` to `[2]`. The log is read again from its start after a restart, so the login line is read again. Never the instance name, an ID, the owner, the driver or the killer's name.
- **The crime stat raised, bleeding and incapacitated** (`CrimeStatRaised`, `Bleeding`, `Incapacitated`): each a marker, a moment with nothing of its text, held in memory for `player_now` and never kept (`docs/ledger.md` "What Is Never Kept"). Bleeding and incapacitated are health (DATA-23).
- **What the survey showed** (the developer's logs on build 13220821, counts only): the login line in every log that joined a server, one `geid` in each log, the player's ID of every purchase and every `<EndMission>`; one `<Vehicle Destroyed>` line for each ship, each at `level [0] -> [2]` with ` authority [` after the killer, every killer's ID a number, and an owner's or killer's ID `0` for a ship with none; of 319 lines, 8 had the player as owner and 69 the player as killer only.
- **A line that gives no event of its own** (`ParsedLine.NoEvent`): a request, an answer that confirms nothing, the login line, and a ship destroyed that was neither the player's nor the player's kill.

## Lines Found, Not Parsed

Lines found in the same survey, read on the PC as tags, counts and shapes with every value masked. Nothing parses them.

| Pattern | What it gives | Seen |
|---|---|---|
| `Added notification "You have joined channel '<ship> : <handle>'."`, `"You have left the channel '…'."` | A voice channel, named after a ship and a player's handle | 47, 13 |
| `<VehicleListQuery> Fetching vehicle list for … completed. Retrieved <n> entitlements out of <n> vehicules.` | How many ships the player has, at a ship terminal, never which | 139 |

- **Not taken**: the voice channel, since it names another player and serves no scenario. The ship count at a terminal was not part of #370 and stays unparsed.
- **Personal data**: the purchase and the claim hold the player's ID, the ship destroyed its owner's and driver's IDs and the killer's name, which may be another player's handle ("The Crew Member's Lines"), and the voice channel a player's handle. So each is read only from its named place, as every line is ("Personal Data").
- **Not found**: a sale, reputation, a refinery job, a crafting job, the contents of the player's ships, hangar or inventory by name, and other players' presence.

## Lines Not to Parse

Each looks useful and is not:

- **`<UpdateNotificationItem>`**: repeats each notification (`Next`, `StartFade`, `Remove`). The `Added notification` line is the event.
- **`<Local Route Guard - Server Rerouted>` and `<Failed to get starmap route data!>`**: about 150 a session, logged for every ship that streams in nearby, the player's or not.
- **`<ATC_Reset_VehiclesBeingStoredCleared>` and `<LandingArea_UnregisterFromExternalSystems_StowingVehicle>`**: logged for every ship and hangar that streams in or out.
- **`<Update Inventory Location>`**: the player's location as numbers, logged at some moves and not others (once in the 23-minute session, at each jump in another).
- **`<Adding non kept item [CSCActorCorpseUtils::…]>`**: a corpse's items. It came before most respawns, but also with no respawn after it, and some respawns had none.
- **`<Vehicle Destroyed>`, for the death**: it came with the death, but a ship can be destroyed with nobody aboard, so the death's notice is the line that says the player died. What it gives of a ship's loss is in "The Crew Member's Lines".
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

- **The handle is in far more lines than `Player[…]`**: in `<EndMission>` and `<CommsNotifications>` beside the contract's values the app keeps, in the inventory, connection and objective-marker lines, in repeated error lines (`[SPAM <n>]`) and quantum travel's errors (`<Trying to QT when not in Idle>`), and in lines with no tag at all. Another player's handle can be in a notification's text (`Quantum Travel Calibration Started By <handle>`). So a value is taken only from its named place in a line, never by searching a line for text, and a real log is read only on the PC, as tags, counts or shapes with every value masked, never as its lines.
- **The app never writes a log line to its own log**, only the event it found, so that the app's log holds no personal data (DATA-5).
- **The parser keeps values only from these lines**: one each from the build, the place of a loading screen, a jurisdiction's name, a quantum target's destination and a route's start, never the route's destination. A value with a control character, or longer than 80 characters, is dropped, and so is a destination that is only digits, an entity ID ("Quantum Travel" in `docs/game-log-travel.md`).
- **From the contract lines** ("Contracts" in `docs/game-log-travel.md`), only: the contract's ID, as a GUID and not the empty one; the end's kind, from a fixed set; the definition, only of letters, digits and `_`, at most 80 characters; and the definition's ID, as a GUID. These IDs name what the game defines, not the player (`docs/ledger.md` "What Is Never Kept"). The accept's title is read too, as a name, but only to match 5.0's tracked contract in memory, and is never written, logged or sent. The handle and the player's ID beside them in `<EndMission>` are never read.
- **From the crew member's lines**, only what "The Crew Member's Lines" names: a shop's and an item's names, a quantity, a price, a blueprint's item, and a ship's class and reason, never an ID. The player's own ID is held in memory only, to tell the player's ship and kills (DATA-4).
- **No other ID, address or handle is kept** (DATA-4).
- **Tests use made-up lines** in the shapes above, with made-up times, never lines from a real log (DEV-7).
- **No log is committed.**
