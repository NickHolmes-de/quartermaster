# Lines Worth Parsing

The part of the game log (`docs/game-log.md`) on the lines of the game's state worth parsing: the game's phase, zones, the ship, and a death and the respawn.

Each entry gives the pattern, a sample with personal data replaced by placeholders and made-up times, what it means and the signal it feeds. Each signal named here is in `GameSignals`.

## The Game's Phase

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

## Zones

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

## The Ship

| Pattern | Meaning | Signal |
|---|---|---|
| `<CEntityComponentShipListProvider::SetVehicleSpawningInformations> SetVehicleSpawningInformations - VehicleEntityId: [<id>], LandingArea: <handle>'s` | The player calls a ship to a hangar or pad. The landing area's name goes on in the next line. | Each ship signal (`GameSignals.ShipSignals`) to its start state (gear down), as assumed state with the line's time, since the ship is new; the quantum drive to unknown. |
| `Added notification "Hangar Request Completed: "` | Air traffic control granted a hangar request, for take-off and landing alike. | none: an event |
| `<Vehicle Control Flow> CVehicleMovementBase::ClearDriver: Local client node [<geid>] releasing control token for '<ship>_<id>' [<id>]` | The player leaves the pilot's seat. | none: see "What the Log Does Not Show" in `docs/game-log.md` |

Samples, from build 13220821:

```text
<2026-01-01T12:01:30.000Z> [Notice] <CEntityComponentShipListProvider::SetVehicleSpawningInformations> SetVehicleSpawningInformations - VehicleEntityId: [<id>], LandingArea: <handle>'s
<2026-01-01T12:01:30.000Z> Large Hangar [Team_GameServices][ASOP]
<2026-01-01T12:04:30.000Z> [Notice] <SHUDEvent_OnNotification> Added notification "Hangar Request Completed: " [3] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]
<2026-01-01T12:06:00.000Z> [Notice] <Vehicle Control Flow> CVehicleMovementBase::ClearDriver: Local client node [<geid>] releasing control token for '<ship>_<id>' [<id>] [Team_CGP4][Vehicle]
```

- **Reliability**: the seat line came in every session in the logs in which the player flew, 37 times in all, for each kind of ship flown. The spawn line came once in the session, as the ship was called.

## A Death and the Respawn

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
- **Counted**: in every log, each unbind was followed by one extra `Spawned!`, and a session that joined once with no unbind had two `Spawned!` (the menu and the join). Corpse lines came before most unbinds, but not all, and twice in the session with no unbind after them (see "Lines Not to Parse" in `docs/game-log.md`).
- **The texts are English**, as with the zones. In a game set to another language the death's notice may not match, so that no respawn is seen and the ship's signals keep their state until the next ship is called. That is the cheaper error: a false respawn made every ship signal unknown while the player was fine.
- **Not yet seen**: a death on foot, and being downed and revived. Whether each logs the notice is open, so a revival may leave a death that makes a later move a respawn.
