# Build on the Game's Local Telemetry First

## Status

Accepted, 2026-11-28. Its "One game-state layer" point is superseded by 0010. Folded into docs/game.md "The Game-State Layer", 2026-12-10.

## Context

This restates the earlier project's ADR 8, which `docs/brief.md` "Decided" records as carried over. The developer made the decision there, and this ADR restates it for this app.

The game has a local telemetry service. Players found and documented it, not CIG:

- It is a gRPC service on `127.0.0.1`, switched on by lines in the channel's `user.cfg` and an environment variable.
- It streams the player's and the ship's state many times a second: the balance, fuel, power, shields, master mode, instruments and vitals.
- 4.10 LIVE streams state but takes no actions. The 5.0 PTU also took actions, until a build that does not start the service at all.
- It is unofficial, so a patch can change or remove it.

The app records play and needs state it can trust. `Game.log` and assumed state cover what the stream does not.

## Decision

**Telemetry is the app's most trusted source of game state, with `Game.log` and assumed state kept for what it does not cover or while it is off, all behind one game-state layer.**

- **State**: while the stream runs, the telemetry source claims each signal it reports, and releases them when the stream stops. The claim is per signal, so that a signal telemetry does not report stays with `Game.log` or assumed state.
- **`Game.log`** stays for what the stream does not show: the game's phase, the zones, quantum travel's target and arrival, and a respawn.
- **One game-state layer** takes every source. A front end, the ledger or a voice command asks it, and never a source, so that a new source changes no caller.
- **Setup**: the service is off by default. The app checks the channel's `user.cfg` and the player's environment variable, and reports what is missing. It adds them only on the player's click, never on its own.
- **Without the service**, because it is switched off, missing from a build, or not answering, the app falls back to `Game.log` and assumed state without an error, so that a patch that removes the service stops nothing.

## Alternatives

- **Wait for CIG to document it.** Not chosen: the service is in the LIVE build now, and the game-state layer takes another source without any caller changing.
- **Telemetry only, dropping `Game.log`.** Not chosen: it says nothing of the player's zone or the game's phase, and nothing at all on a build without the service.
- **`Game.log` only.** Not chosen: it holds neither the balance nor the fuel, which the ledger needs.

## Consequences

- The ledger reads the balance and the fuel from the stream, in the order of trust the layer sets.
- The service can change or vanish with any patch. The app has to notice that and fall back, and `docs/telemetry.md` is checked after each patch.
- Each signal has more than one source, and each needs its tests.
- The app may write to the player's `user.cfg`, a file of the player's and not the game's process, so the ground rule "Nothing touches the game's process" holds.
- The stream runs only while the game runs (`docs/brief.md` "Runs on Its Own").
