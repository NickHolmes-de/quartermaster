# Quantum Travel and Contracts in the Log

The part of the game log (`docs/game-log.md`) on the lines of quantum travel and contracts worth parsing, which the ledger reads, in the form "Lines Worth Parsing" in `docs/game-log-lines.md` gives.

## Quantum Travel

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

### The Route Line

- **When it comes**: only when the player's own ship works out a route. That happens at each target set, beside the target line and with its time, and at each `<Player Requested Fuel to Quantum Target - Local>`, which comes when the player asks for the fuel to a target before setting it. On 4.10, a session's route lines were its targets plus those requests, in every log. It never came with an arrival alone, nor when no target was set.
- **Never as crew**: it is the ship's navigation (`CSCItemNavigation`) on the PC of the player who set the target. The 4.10 sessions as crew had arrivals (up to 11) and no route line, so it can't name the place after a jump made as crew (#339). On foot it was never seen.
- **`<start>` is a display name**, as the starmap shows it, never an entity name. It names the smallest named zone the ship is in:
  - a city (`Levski`, `New Babbage`, `Area18`, `Orison`) or a station (`Port Tressler`, `Seraphim Station`, `Nyx Gateway`, `MIC-L1 Shallow Frontier Station`), at its pads and in the space around it
  - a Lagrange point (`MIC L1`, `PYR2 L4`), a planet or moon (`microTech`, `Daymar`, `Nyx I`, `Pyro IV`) or an asteroid field (`Asteroid Cluster`), in the space around it
  - the system (`Stanton`, `Stanton System`, `Nyx`, `Nyx System`, `Pyro System`), in open space.
  Of the 2,534 lines, a fifth named a system. None named a hangar, a pad or an outpost; whether a target set at an outpost names it is not known. So a start is the player's place only when the store finds it as a place below a system ("Where the Player Is"). Some names are in two systems (`Nyx Gateway` in Stanton and in Pyro). One had a trailing space (`Magda `), which the parser trims.
- **`<destination>` is the target's**: in every pair, it is the destination of the target line beside it. So it adds nothing, and it is not kept. A crew member's log has no route line to stand in for the target line.
- **Matched** by its tag, `<Calculate Route>`, and the fixed text `Projected Start Location is `. `<Calculate Route!>` is a line of another shape and matches nothing. The start is the text up to ` for route to destination`, kept as every name is ("Personal Data" in `docs/game-log.md`).
- **What it holds besides**: the ship's class and its entity ID (`<ship>_<id>[<id>]`), which are never kept, and a counter. No start in any log held a handle.

## Contracts

Seen in build 13220821, `Abandon` up to build 12519617. `GameLogParser` reads three of these lines, each into an event of its own: the accept, `<EndMission>` and the objective marker ("What the Parser Reads"). The recorder writes the ledger's `contract` records from them, as `docs/ledger-runs.md` "A Contract" says, with every value but the title. Each line carries the contract's ID, a GUID, which names the contract and not the player.

| Pattern | Meaning | The recorder makes it |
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

### What the Parser Reads

Each value comes only from its named place in its line, and is null in the event when it is not what it should be, so that the line still counts as its kind ("Personal Data" in `docs/game-log.md`). An ID is a GUID in its usual form (`D`), and the empty GUID, which names no contract, is none.

- **The accept** (`ContractAcceptedLine`): `Added notification "Contract Accepted: ` matched among the notifications. The title is the text up to the `: " [` that ends the notification, never up to the next `"`, checked as a name (no control character, at most 80 characters); it is only for 5.0's match in memory (`docs/ledger-runs.md` "A Contract", "Its key"), and never leaves the holder of the event. The contract's ID is `MissionId: [<id>]`, read only after the title, so that a title can't stand in for it. A line without the notification's end keeps neither.
- **The end** (`ContractEndedLine`): the tag `<EndMission>` and the text `Ending mission for player.`. The contract's ID is `MissionId[<id>]`, and `CompletionType[<type>]` gives `ContractEnd`: `Complete` is `Completed`, `Fail` `Failed`, `Abandon` `Abandoned`, and any other word of letters `Ended`. A type that is not a word of letters is none.
- **The marker** (`ObjectiveMarkedLine`): the tag `<CLocalMissionPhaseMarker::CreateMarker>` and the text `Creating objective marker:`. It gives the contract's ID (`missionId [<id>]`), the definition (`contract [<definition>]`, only letters, digits and `_`, at most 80 characters) and the definition's ID (`contractDefinitionId[<id>]`, `docs/ledger-runs.md` "A Contract's Faction").
- **Never read**: the handle and the player's ID in `<EndMission>`, and the marker's generator, objective, entity, zone and position.
