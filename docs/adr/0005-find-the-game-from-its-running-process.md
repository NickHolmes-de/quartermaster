# Find the Game from Its Running Process

## Status

Folded into docs/game.md "Finding the Running Game", 2026-12-10.

## Context

This restates the earlier project's ADR 5, which `docs/brief.md` "Decided" records as carried over. The developer made the decision there, and this ADR restates it for this app. The earlier project's ADR 7, which took the game's start and stop from another application's events, is not carried over, since no such application tells this app when the game starts and stops.

The app needs the game's folder for `Game.log` and the player's `actionmaps.xml`, and the extraction tool of ADR 0006 needs it for `Data.p4k`. The folder differs per channel (LIVE, PTU, tech preview). The app also needs to know when the game runs, since it records only then (`docs/brief.md` "Runs on Its Own").

## Decision

**The app watches for the running `StarCitizen.exe` itself, and finds the game's folder and channel from its path, with a folder in the settings as an override.**

- **Watching**: while the game is not running, the app checks for its process every 5 seconds and does nothing else. While it runs, the app records.
- The game runs from `<install>\StarCitizen\<channel>\Bin64\`, so its image path gives the folder and the channel at once.
- The path is read with `QueryFullProcessImageName` on a handle opened for limited query only. It reads none of the game's memory, so it keeps the ground rule "Nothing touches the game's process".
- The last folder seen is kept in the settings, so that the tools that need the folder work before the game starts.
- The override in the settings is used whenever it is set. It covers Easy Anti-Cheat refusing even a limited handle.
- The extraction tool takes the folder as an argument, or else uses the one the app last saw.

## Alternatives

- **The RSI Launcher's own files.** Not chosen: their format is undocumented and changes with the launcher.
- **Only a folder the player chooses.** Not chosen: it needs setting up, and again when the game moves or the player starts another channel.
- **Another application's events for the game's start and stop.** Not chosen: this app has no such application, and it must work whether or not a front end is connected.

## Consequences

- No setup in the usual case, and the app follows whichever channel the player starts.
- A check every 5 seconds costs almost nothing, and the app takes up to 5 seconds to notice the game start.
- Until the game has run once, the app knows no folder unless the override is set.
- If Easy Anti-Cheat refuses the handle, the player must set the override, and a channel change means setting it again.
