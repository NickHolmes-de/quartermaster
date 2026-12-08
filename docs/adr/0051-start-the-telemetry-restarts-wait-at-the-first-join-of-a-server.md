# Start the Telemetry Restart's Wait at the First Join of a Server

## Status

Superseded by 0052, 2026-12-08.

## Context

ADR 0050 "Game Telemetry, the first step" has the restart's words said again when the service has not answered once the game has run for 2 minutes after the start that follows an adding (`TelemetrySetup.AnswerWait`). This ADR replaces that one point. The rest of ADR 0050 stands.

- **The service answers only once the player is loaded in** (`docs/telemetry.md` "Switching It On", "When it answers"). Seen on LIVE, it did not answer for about a minute after the process started.
- **A load to the menu and into the universe can take longer than 2 minutes.** Then a player who did quit the launcher is told to quit it and restart again, though nothing is wrong.
- **The app already reads the join**: `Game.log`'s `<Join PU>` line is `GameLogKind.JoinedServer` (`docs/game-log-lines.md`).

The developer answered #612, found in #607's review, with this decision.

## Decision

**The restart's wait of 2 minutes starts at the first join of a server in a game run that follows an adding, as `Game.log` gives it, not at the game's start.**

- **The first join of the run starts it**: a later join, as at a change of server, leaves the wait running, so that hopping servers never puts the prompt off.
- **The length stays 2 minutes**, since it now runs from when the service should answer at once.
- **The rest is as ADR 0050 has it**: an answer or the next start ends the words, and the game's stop cancels the wait.

## Alternatives

- **Keep 2 minutes from the process's start.** Not chosen: a slow load brings a false prompt.
- **Lengthen the wait from the start**, to 5 minutes say. Not chosen: fewer false prompts, but a slow load can still bring one, and a launcher left running is found later on every load.

## Consequences

- A slow load never asks for a needless restart.
- A run that never loads in, as when the player stays in the menu, never says the words again. The player has no stream to miss there.
- The wait depends on one log line, `<Join PU>`. A patch that changes it stops the words being said again, and shows in the log's counts of lines of no known kind (`docs/game-log.md`), as for every line the app parses.
- `docs/telemetry.md` "The Setup Check" says where the wait starts.
