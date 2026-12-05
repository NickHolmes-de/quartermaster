# The Game Log

Which lines of Star Citizen's `Game.log` are reliable enough to use, what each means, and which events the log does not show, so that they wait for telemetry. The app tails the log throughout each run of the game and feeds these lines into the game-state layer ("Tailing", `docs/game.md` "The Game-State Layer"). The ledger takes a session's start and end, from the game's phase, and the zone from it (`docs/brief.md` "The Ledger").

The findings come from the developer's logs on LIVE:

- **A play session on 4.10 (build 13220821)**: loading, joining a server, calling a ship, take-off, landing and leaving the game. It is the main source.
- **A later session on the same build**: a death in a ship and its respawn, and a contract another player shared.
- **Five later sessions on the same build**, with contracts taken, completed and failed: the contract lines ("Contracts"), read locally and only as tags, counts and shapes with every value masked.
- **The logs of the builds before it**, for what those sessions did not do: quantum travel (build 13165946), respawning (builds 12519617 to 12660092), and an abandoned contract (up to build 12519617).

CIG changes what the game logs, so each line below names the build it was last seen in. A line not seen in the current build is marked as such. The reader has not run on a play session yet (#37).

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

- **An event** (`GameLogEvent`) is a union of six cases, each with the line's time. The five kinds that carry a value the app keeps have a case each, naming it: `BuildNamedLine.Build`, `InGameLine.Place`, `JurisdictionEnteredLine.Jurisdiction`, `QuantumTargetedLine.Destination` and `RouteCalculatedLine.Start`, each null when the line's value is not what it should be. Every other kind is a `MarkerLine`, which carries only its `GameLogKind`, so that no kind holds a value it has no use for. `Kind` and `Time` read the same from any case.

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
- **Counted** (GAME-10): `GameLogSource.Counts` holds how many of the run's lines were events, of no known kind, without a time, or dropped by the bounds, and how many of the events were zone crossings ("Zones"), so that a game in a language whose notices the parser doesn't know shows as none. The app's log gets them, as counts only, at each new run of the game and at the app's shutdown, so that a patch that changes the log shows as a rise in lines of no known kind. The reader's count of dropped lines only grows over its life, and the source takes what it gained since the counts were last logged, so that the count is never lost or negative.

## Lines Worth Parsing

Each entry gives the pattern, a sample with personal data replaced by placeholders and made-up times, what it means and the signal it feeds. Each signal named here is in `GameSignals`.

### The Game's Phase

These feed `game_status`, which the process sets to `running` (`docs/game.md` "The Game-State Layer"). The states from the log are `loading`, `menu` and `in_game`. A join and a leave are `loading` too. A session runs from the join to the leave (`docs/brief.md` "The Ledger").

| Pattern | Meaning | Signal |
|---|---|---|
| `[CGlobalGameUI::OpenLoadingScreen] Started` | A loading screen opens: at the start, on joining a server, and on going back to the menu. | `game_status` = `loading` |
| `Loading screen for Frontend_Main : <rules> closed after <s> seconds` | The main menu is ready. | `game_status` = `menu` |
| `<Join PU> address[…] port[…] shard[…] locationId[…]` | The player joins a server of the universe. A loading screen follows. | `game_status` = `loading` |
| `Loading screen for <place> : <rules> closed after <s> seconds`, with a place other than `Frontend_Main` | The player is in the universe. The place is where they spawned (`Nyx`, `pu`); the rules say `SC_Frontend` here too, so the place decides. | `game_status` = `in_game` |
| `<Channel Disconnected> cause=30016 reason="Remote Disconnect - Player requested disconnect"` | The player leaves the server, to the menu or to quit. The menu's loading screen or `<SystemQuit>` follows. | `game_status` = `loading` |
| `<SystemQuit> CSystem::Quit invoked with - cause=<n>, reason=<text>` | The game quits. The process's stop follows within seconds. | none: the process sets `not_running`. The ledger keeps it as a session's end and the game's quit |

Samples, from build 13220821:

```text
<2026-01-01T12:00:15.000Z> [CGlobalGameUI::OpenLoadingScreen] Started
<2026-01-01T12:00:17.000Z> Loading screen for Frontend_Main : SC_Frontend closed after 1.50 seconds
<2026-01-01T12:00:45.000Z> [Notice] <Join PU> address[<ip>] port[<port>] shard[<shard>] locationId[<id>] [Team_GameServices][GIM][Matchmaking]
<2026-01-01T12:01:25.000Z> Loading screen for Nyx : SC_Frontend closed after 38.00 seconds
<2026-01-01T12:22:00.000Z> [Notice] <Channel Disconnected> cause=30016 reason="Remote Disconnect - Player requested disconnect" frame=<n> isRemote=1 viewState=eCVS_InGame map="megamap" gamerules="SC_Default" hostType="Replicant" remoteAddr=<ip>:<port> … nickname="<handle>" playerGEID=<geid> … [Team_Network][Network][Gateway][Disconnection]
<2026-01-01T12:22:00.010Z> [Notice] <SystemQuit> CSystem::Quit invoked with - cause=30016, reason=Quit via console command, exitCode=0, thread id=<n>, main thread id=<n> [Team_Unknown][System]
```

- **Reliability**: all six were in every full session in the logs, in the same order, and each loading screen that opened also closed. A log that ends without `<SystemQuit>` was most likely a crash; the process's stop covers it.
- **`Spawned!` is not the moment the player is in game**: in the session, `[CSessionManager::OnClientSpawned] Spawned!` came about 10 seconds before the loading screen closed, while the screen still showed.
- **The other `<Channel Disconnected>`**, with `cause=30010 reason="Nub destroyed"` and `gamerules="SC_Frontend"`, is the menu's local server closing at the join. It is not a leave.

### Zones

The game announces each zone the player enters or leaves. Only the `<SHUDEvent_OnNotification> Added notification` line counts: `<UpdateNotificationItem>` repeats each notification up to four times as it shows and fades.

| Pattern | Meaning | Signal |
|---|---|---|
| `Added notification "Entering Armistice Zone - Combat Prohibited: "` | The player enters an armistice zone, where weapons are locked. | `armistice` = `inside` |
| `Added notification "Leaving Armistice Zone - Caution Advised: "` | The player leaves it. | `armistice` = `outside` |
| `Added notification "Entered Monitored Space: "` | The player enters monitored space, where crimes are reported. | `monitored_space` = `inside` |
| `Added notification "Exited Monitored Space: "` | The player leaves it. | `monitored_space` = `outside` |
| `Added notification "Entered <name> Jurisdiction: "` | The player enters a jurisdiction (`UEE`, `People's Alliance`, `Ungoverned`). | none: an event, whose name the ledger keeps (`JurisdictionEnteredLine.Jurisdiction`) |

Sample, from build 13220821:

```text
<2026-01-01T12:04:00.000Z> [Notice] <SHUDEvent_OnNotification> Added notification "Entering Armistice Zone - Combat Prohibited: " [5] to queue. New queue size: 3, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]
```

- **Unknown until the first notification**: on joining in a hangar, the game announced monitored space but no armistice zone. After a respawn it announced both. So both signals start unknown at each join, and are set by the first notification.
- **The texts are English**, as the game shows them. A game set to another language may log other texts; this was not tried. `docs/acceptance.md` step 79 tries it: the app's counts of that run of the game name its zone crossings, which are none when the parser does not know the notices.

### The Ship

| Pattern | Meaning | Signal |
|---|---|---|
| `<CEntityComponentShipListProvider::SetVehicleSpawningInformations> SetVehicleSpawningInformations - VehicleEntityId: [<id>], LandingArea: <handle>'s` | The player calls a ship to a hangar or pad. The landing area's name goes on in the next line. | Each ship signal (`GameSignals.ShipSignals`) to its start state (gear down), as assumed state with the line's time, since the ship is new; the quantum drive to unknown. |
| `Added notification "Hangar Request Completed: "` | Air traffic control granted a hangar request, for take-off and landing alike. | none: an event |
| `<Vehicle Control Flow> CVehicleMovementBase::ClearDriver: Local client node [<geid>] releasing control token for '<ship>_<id>' [<id>]` | The player leaves the pilot's seat. | none: see "What the Log Does Not Show" |

Samples, from build 13220821:

```text
<2026-01-01T12:01:30.000Z> [Notice] <CEntityComponentShipListProvider::SetVehicleSpawningInformations> SetVehicleSpawningInformations - VehicleEntityId: [<id>], LandingArea: <handle>'s
<2026-01-01T12:01:30.000Z> Large Hangar [Team_GameServices][ASOP]
<2026-01-01T12:04:30.000Z> [Notice] <SHUDEvent_OnNotification> Added notification "Hangar Request Completed: " [3] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]
<2026-01-01T12:06:00.000Z> [Notice] <Vehicle Control Flow> CVehicleMovementBase::ClearDriver: Local client node [<geid>] releasing control token for '<ship>_<id>' [<id>] [Team_CGP4][Vehicle]
```

- **Reliability**: the seat line came in every session in the logs in which the player flew, 37 times in all, for each kind of ship flown. The spawn line came once in the session, as the ship was called.

### Quantum Travel

Seen in builds 13165946 and 13220821. The route line has the same shape in every build of the developer's logs, from 10733565 on: about 2,500 lines.

| Pattern | Meaning | Signal |
|---|---|---|
| `<Player Selected Quantum Target - Local> … \| <ship>_<id>[<id>]\|CSCItemNavigation::OnPlayerSelectedQuantumTarget\|Player has selected point <destination> as their destination` | The player sets a quantum target. | `quantum_drive` = `targeted`; the layer keeps no destination, the ledger does |
| `<Calculate Route> … \| <ship>_<id>[<id>]\|CSCItemNavigation::CalculateRoute\|Projected Start Location is <start> for route to destination <destination>` | The player's ship works out a route from where it is. | none: an event, `RouteCalculatedLine`, whose start reaches `CurrentTrip` as `RouteCalculated`, where it stands for where the player is (`docs/locations.md` "Where the Player Is"), and reaches the recorder, which writes the start on the target it follows (`docs/ledger.md` "The Context") |
| `<Quantum Drive Arrived - Arrived at Final Destination> … \| <ship>_<id>[<id>]\|CSCItemNavigation::OnQuantumDriveArrived` | The jump ends at its destination. | `quantum_drive` = `idle` |

Samples, the target and the arrival from build 13165946, the route from build 13220821:

```text
<2026-01-01T12:10:00.000Z> [Notice] <Player Selected Quantum Target - Local> [ItemNavigation][CL][<n>] | NOT AUTH | <ship>_<id>[<id>]|CSCItemNavigation::OnPlayerSelectedQuantumTarget|Player has selected point <destination> as their destination, routing locally [Team_CGP4][QuantumTravel]
<2026-01-01T12:10:00.000Z> [Notice] <Calculate Route> [ItemNavigation][CL][<n>] | NOT AUTH | <ship>_<id>[<id>]|CSCItemNavigation::CalculateRoute|Projected Start Location is Levski for route to destination levski_all-001 [Team_CGP4][QuantumTravel]
<2026-01-01T12:12:20.000Z> [Notice] <Quantum Drive Arrived - Arrived at Final Destination> [ItemNavigation][CL][<n>] | NOT AUTH | <ship>_<id>[<id>]|CSCItemNavigation::OnQuantumDriveArrived|Quantum Drive has arrived at final destination [Team_CGP4][QuantumTravel]
```

- **Reliability**: every session with a jump had the arrival line. A target is set more often than jumped to (9 targets and 4 arrivals in one session), and one session had 2 arrivals with no target line, so the two lines are not a pair. `<Player Requested Fuel to Quantum Target - Server Routing>` comes with each target and adds nothing.
- **The start of the jump is not logged**, so the log cannot say that the drive is spooling or travelling. `targeted` means only that a target is set, since a target is set more often than jumped to, and arrival ends it.
- **A destination is an entity name**: a station's or city's (`levski_all-001`, `Area18_City_objectContainer`), a jump point's (`rs_ext_nyx-castra_jp1`), or a mission beacon's (`MISSION_QT_Bounty_Beacon_<id>`). On PTU build 13284307, every destination was a 12-digit entity ID instead, in all 20 target lines, and the route line's destination was the same ID. No earlier build had one. The parser drops a destination that is only digits, so that no ID is kept and none reaches the store, which can't map one. Such a target line still sets `quantum_drive` = `targeted`, but its jump names no place, so on that build the route line's start is the only name of the player's place (`docs/ledger-legs.md` "A Stop's Name").

#### The Route Line

- **When it comes**: only when the player's own ship works out a route. That happens at each target set, beside the target line and with its time, and at each `<Player Requested Fuel to Quantum Target - Local>`, which comes when the player asks for the fuel to a target before setting it. On 4.10, a session's route lines were its targets plus those requests, in every log. It never came with an arrival alone, nor when no target was set.
- **Never as crew**: it is the ship's navigation (`CSCItemNavigation`) on the PC of the player who set the target. The 4.10 sessions as crew had arrivals (up to 11) and no route line, so it can't name the place after a jump made as crew (#339). On foot it was never seen.
- **`<start>` is a display name**, as the starmap shows it, never an entity name. It names the smallest named zone the ship is in:
  - a city (`Levski`, `New Babbage`, `Area18`, `Orison`) or a station (`Port Tressler`, `Seraphim Station`, `Nyx Gateway`, `MIC-L1 Shallow Frontier Station`), at its pads and in the space around it
  - a Lagrange point (`MIC L1`, `PYR2 L4`), a planet or moon (`microTech`, `Daymar`, `Nyx I`, `Pyro IV`) or an asteroid field (`Asteroid Cluster`), in the space around it
  - the system (`Stanton`, `Stanton System`, `Nyx`, `Nyx System`, `Pyro System`), in open space.
  Of the 2,534 lines, a fifth named a system. None named a hangar, a pad or an outpost; whether a target set at an outpost names it is not known. So a start is the player's place only when the store finds it as a place below a system ("Where the Player Is"). Some names are in two systems (`Nyx Gateway` in Stanton and in Pyro). One had a trailing space (`Magda `), which the parser trims.
- **`<destination>` is the target's**: in every pair, it is the destination of the target line beside it. So it adds nothing, and it is not kept. A crew member's log has no route line to stand in for the target line.
- **Matched** by its tag, `<Calculate Route>`, and the fixed text `Projected Start Location is `. `<Calculate Route!>` is a line of another shape and matches nothing. The start is the text up to ` for route to destination`, kept as every name is ("Personal Data").
- **What it holds besides**: the ship's class and its entity ID (`<ship>_<id>[<id>]`), which are never kept, and a counter. No start in any log held a handle.

### A Death and the Respawn

Seen in build 13220821, in one death: the player's ship self-destructed with the player aboard. `docs/acceptance.md` step 48 checks it in play: after a death and a respawn, the app's log notes "Game.log shows a death" and then "Game.log shows a respawn, so the ship's signals are unknown", lines that name only that each happened (DATA-5).

| Pattern | Meaning | Signal |
|---|---|---|
| `Added notification "Standby, Local Emergency Services Are En Route: "` | The player has died. It came in the same second as the ship's `<Vehicle Destroyed>` line. | none: it makes the next unbind and spawn a respawn |
| `<Recv Unbind Batch Add Player> Unbind Batch Add sent for player in batch <n> …`, then `[CSessionManager::OnClientSpawned] Spawned!` within a few seconds, on the same server, after a death on that server | The player respawns. | Every ship signal to unknown, since the player is no longer in the ship. A spawn more than 15 s after the unbind (`GameLogSource.RespawnWindow`) is no respawn. |

Samples, the notification from build 13220821 and the pair from build 12660092:

```text
<2026-01-01T12:14:00.000Z> [Notice] <SHUDEvent_OnNotification> Added notification "Standby, Local Emergency Services Are En Route: " [5] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]
<2026-01-01T12:15:00.000Z> [Notice] <Recv Unbind Batch Add Player> Unbind Batch Add sent for player in batch <n> ViewName="Replicant <ip>:<port>" connection={3, 0} node_id=<id> playerGEID=<geid> sessionId="<id>" … [Team_Network][Network][Replication]
<2026-01-01T12:15:05.000Z> [CSessionManager::OnClientSpawned] Spawned!
```

- **The pair comes without a death too**: in the session on build 13220821, the unbind and `Spawned!` came in the same second when the player accepted a contract another player shared, with no death. The unbind's parent was the player's own ship. So the pair also marks the player being moved, and only a death before it makes it a respawn. A pair with no death is noted in the app's log ("an unbind and a spawn with no death before them, so no respawn"), and changes no signal.
- **A death counts once, on its server**: a respawn uses it up, and a join forgets it, so that a later move is no respawn.
- **The respawn comes when the player chooses it**: 18 seconds after the death in the session, and it can be minutes. So the death has no window; the pair has one.
- **Counted**: in every log, each unbind was followed by one extra `Spawned!`, and a session that joined once with no unbind had two `Spawned!` (the menu and the join). Corpse lines came before most unbinds, but not all, and twice in the session with no unbind after them (see "Lines Not to Parse").
- **The texts are English**, as with the zones. In a game set to another language the death's notice may not match, so that no respawn is seen and the ship's signals keep their state until the next ship is called. That is the cheaper error: a false respawn made every ship signal unknown while the player was fine.
- **Not yet seen**: a death on foot, and being downed and revived. Whether each logs the notice is open, so a revival may leave a death that makes a later move a respawn.

### Contracts

Seen in build 13220821, `Abandon` up to build 12519617. No parser reads these lines yet: which of them become the ledger's records is ADR 0022, not yet built (`docs/ledger-runs.md` "A Contract"). Each carries the contract's ID, a GUID, which names the contract and not the player.

| Pattern | Meaning | ADR 0022 makes it |
|---|---|---|
| `Added notification "Contract Accepted: <title>: "` … `MissionId: [<id>]` | The player takes a contract. The game announces it again for contracts already held, several at one moment, with no join between. | A `contract` record with `taken`, the first time in a run of the game |
| `<EndMission> Ending mission for player. MissionId[<id>] Player[<handle>] PlayerId[<geid>] CompletionType[<type>] Reason[…]` | The contract ends. `<type>` is `Complete`, `Fail`, `Abandon` or `Deactivate`. | A `contract` record with `completed`, `failed`, `abandoned` or `ended` |
| `Added notification "Contract Complete: <title>: "`, `"Contract Failed: <title>: "` | The end, as the player sees it. It came 2 to 3 ms after `<EndMission>`, with the same ID. | Not parsed: `<EndMission>` says it |
| `<MissionEnded> Received MissionEnded push message for: mission_id <id> - mission_state <state>` | The end, from the game's services, within 3 ms of `<EndMission>`. `<state>` is `MISSION_STATE_COMPLETED`, `_FAILED`, `_ENDED`, `_EXPIRED` or `_WITHDRAWN`. | Not parsed: `<EndMission>` says it |
| `<CLocalMissionPhaseMarker::CreateMarker> Creating objective marker: missionId [<id>], … contract [<definition>], …` | An objective's marker. `<definition>` names the contract's definition: its first part the giver, and often a part its difficulty (`InterSec_Bounty_Nyx_Hard`). It came at or just before the accept, and again at later objectives. | The contract's `definition` |
| `<CommsNotifications> SendCommsNotification +Missions.Organization.<giver>,…,Missions.MissionType.<type>,…,Missions.CommsNotifications.MissionAccept - […] - Mission: [<id>], Player: <handle>[<geid>]` | A comms call at an accept, naming the giver's organisation and the mission's type. It came at 5 of 9 accepts, and named only the generic `MissionGiver` at one. Once, a line of the same tag said a call was skipped because the contract was not tracked. | Not parsed: the definition names the giver at every accept |
| `Added notification "New Objective: <text>: "`, `"Objective Complete: <text>: "`, `"Objective Withdrawn: <text>: "` | An objective given, done or withdrawn, with the contract's ID. | Not parsed: no report uses them |
| `Added notification "Contract Shared: <title>: "` | Another player offers a contract. It always carries the empty ID, and the accept that follows, two or three seconds later, has the contract's own. | Not parsed: an offer, not a taking |
| `Added notification "Contract Available: <title>: "` | A contract offered to the player, with its ID. | Not parsed: an offer, not a taking |

Samples, made up in the shapes of build 13220821:

```text
<2026-01-01T12:20:00.000Z> [Notice] <CLocalMissionPhaseMarker::CreateMarker> Creating objective marker: missionId [<id>], generator name [<name>], contract [Example_Bounty_Nyx_Hard], contractDefinitionId[<id>], objectiveId [<id>], markerEntityId [<id>], zoneHostId [<id>], position [<x,y,z>] [Team_MissionFeatures][Missions]
<2026-01-01T12:20:00.004Z> [Notice] <CommsNotifications> SendCommsNotification +Missions.Organization.Example,Missions.Organization.Example.<person>,Missions.MissionType.Bounty,Missions.CommsNotifications.MissionAccept - [<id>] - Mission: [<id>], Player: <handle>[<geid>] [Team_MissionFeatures][Missions]
<2026-01-01T12:20:00.005Z> [Notice] <SHUDEvent_OnNotification> Added notification "Contract Accepted: Example Bounty: " [5] to queue. New queue size: 1, MissionId: [<id>], ObjectiveId: [<id>] [Team_CoreGameplayFeatures][Missions][Comms]
<2026-01-01T12:20:00.006Z> [Notice] <SHUDEvent_OnNotification> Added notification "New Objective: Go to Example Station: " [5] to queue. New queue size: 2, MissionId: [<id>], ObjectiveId: [<id>] [Team_CoreGameplayFeatures][Missions][Comms]
<2026-01-01T12:45:00.000Z> [Notice] <EndMission> Ending mission for player. MissionId[<id>] Player[<handle>] PlayerId[<geid>] CompletionType[Complete] Reason[<reason>] [Team_MissionFeatures][Missions]
<2026-01-01T12:45:00.000Z> [Notice] <MissionEnded> Received MissionEnded push message for: mission_id <id> - mission_state MISSION_STATE_COMPLETED [Team_GameServices][Missions]
<2026-01-01T12:45:00.002Z> [Notice] <SHUDEvent_OnNotification> Added notification "Contract Complete: Example Bounty: " [5] to queue. New queue size: 1, MissionId: [<id>], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]
```

- **Reliability**: in the five sessions, each of 9 contracts taken had its accept and its marker, and each of the 6 that ended had `<EndMission>`, its notification and `<MissionEnded>`, with the same ID. Three were taken and not ended within their log, so a contract lasts beyond a session. Over the developer's logs from build 9982497 on, `<EndMission>` came with `Complete`, `Fail`, `Abandon` and `Deactivate`.
- **The reward** came less than a second after an `<EndMission>` that completed, in each case the developer watched in the app's telemetry. No line names its amount.
- **A definition's parts vary**: `<giver>_<type>_<system>_<difficulty>` most often, but also `<giver>_<system>_<type>_<difficulty>_0`, one with no difficulty (`InterSec_Nyx_TSG_Solo_AssistShipInCombat`), and one with parts after it (`…_Nyx_Super_Van`). The giver is an organisation (`InterSec`, `BountyHuntersGuild`) or a person who gives contracts (`Vaughn`, `Battaglia`). The comms line spells one giver otherwise (`BountyHunterGuild`).
- **A title can hold quote marks**, so a title is never taken as the text up to the next `"`. The ID and the definition are the values the ADR keeps, never the title.
- **The texts are English**, as with the zones. `<EndMission>` and the marker are not shown to the player, so their text likely doesn't follow the game's language.

## Lines Found, Not Parsed

Lines that give a fact the crew member needs (`docs/crew-member-facts.md` "The Facts and Their Sources"), found in a survey of the developer's 4.10 logs (#363, #366), read on the PC as tags, counts and shapes with every value masked. Nothing parses them yet. Which are taken, and what of each is kept, is below the samples (#370). The values are to be kept as the ledger's raw events and read through the crew member's store (`docs/crew-member-store.md` "The Store and Its Queries", waiting on ADR 0026), and the ledger's design names each field with its feature (DATA-3).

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

- **A purchase**: the shop's name (`shopName`), the item's class name (`itemName`, which names its record in the archive, `docs/game-data.md`), the quantity and the price, kept only once `RmShopFlowResponse` with `result[Success]` follows. Whether `client_price` is the unit's or the whole purchase's is worked out for each purchase: the code compares it, and it times the quantity, with the balance change the stream shows beside it, and keeps the whole purchase's price by the reading that matches. When neither matches, or no balance change is beside it, the purchase is kept without a price. With a quantity of 1 the two readings are one.
- **A blueprint received**: the item's display name.
- **A ship destroyed**, in two cases, each as a moment with the ship's class and the reason:
  - the player's own ship lost, known by the owner's ID matching the player's;
  - a ship the player destroyed, known by the killer matching the player.
  Any other ship's line is dropped. Never the instance name, an ID, the level, the owner, the driver or the killer's name.
- **A claim**: that a claim was made, once `RmTokenResponseClaim` answers `Success`, so that the balance change after it is marked as the claim.
- **The crime stat raised, bleeding and incapacitated**: each as a moment, with nothing of its text. Bleeding and incapacitated are health (DATA-23).
- **Not taken**: the voice channel, since it names another player and serves no scenario. The ship count at a terminal was not part of #370 and stays unparsed.

- **Personal data**: the purchase and the claim hold the player's ID, the ship destroyed its owner's and driver's IDs and the killer's name, which may be another player's handle, and the voice channel a player's handle. So each is read only from its named place, as every line is ("Personal Data"). The player's own ID and handle, from the lines that name the player, are held in memory only to tell the player's ship and the player's kills, for this run of the game, and are never kept or written to the app's log (DATA-4, DATA-5).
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
- **Where the player is, by name, at every moment**: the log gives location numbers. The spawn place (`Nyx`, `pu`) in the loading-screen line names a system or the universe. The route line's start ("The Route Line") names a place, but only when the player sets a target or asks for its fuel. So between those moments, and after a jump made as crew, no line says where the player is.

## Personal Data

The log holds the player's handle, their account and character IDs (GEID), other players' handles, server addresses, session and shard IDs, the PC's name and Windows user, and the times of play (`docs/brief.md` "Personal Data"). So:

- **The handle is in far more lines than `Player[…]`**: in `<EndMission>` and `<CommsNotifications>` beside the values ADR 0022 keeps, in the inventory, connection and objective-marker lines, in repeated error lines (`[SPAM <n>]`) and quantum travel's errors (`<Trying to QT when not in Idle>`), and in lines with no tag at all. Another player's handle can be in a notification's text (`Quantum Travel Calibration Started By <handle>`). So a value is taken only from its named place in a line, never by searching a line for text, and a real log is read only on the PC, as tags, counts or shapes with every value masked, never as its lines.
- **The app never writes a log line to its own log**, only the event it found, so that the app's log holds no personal data (DATA-5).
- **The parser keeps one value from a line, and only from these**: the build, the place of a loading screen, a jurisdiction's name, a quantum target's destination and a route's start, never the route's destination. A value with a control character, or longer than 80 characters, is dropped, and so is a destination that is only digits, an entity ID ("Quantum Travel"). No ID, address or handle is kept (DATA-4).
- **Tests use made-up lines** in the shapes above, with made-up times, never lines from a real log (DEV-7).
- **No log is committed.**
