# Extract the Default Bindings from the Game Archive

## Status

Folded into docs/bindings.md "The Tool", 2026-12-10.

## Context

This restates the earlier project's ADR 4, which `docs/brief.md` "Decided" records as carried over. The developer made the decision there, and this ADR restates it for this app.

Where telemetry takes no action (4.10 LIVE, say), the app sends an action as the scan code of the player's key (`docs/brief.md` "Open Points"). The player's `actionmaps.xml` holds only the bindings the player changed. To know the key of an action the player never touched, the app needs the game's defaults, which ship in `defaultProfile.xml` inside the game's `Data.p4k` archive.

## Decision

**A tool in the repo extracts the default bindings from `Data.p4k` and generates the app's actions table.**

- The developer runs the tool after a game patch that changes bindings. The generated table is committed, so that the app reads no archive at run time.
- The tool reads only the entries it needs from the archive, and never writes to the game's folder.
- The table holds every action in the default profile: its action-map name, its default binding and its category. A display name comes from the archive where the archive holds one.
- Archive entries are ZStandard-compressed, so the tool needs a ZStandard decoder. Which package provides it is the developer's decision, proposed by the task that builds the tool.
- The tool finds the game's folder as ADR 0005 says.

## Alternatives

- **A curated table of the actions the app offers, checked in game by hand.** Not chosen: it covers only the actions in the table, and has to be checked by hand after each patch.
- **A file the developer extracts by hand with a community tool such as unp4k.** Not chosen: an external tool in the loop at each patch.
- **The app extracting the defaults at run time from the player's own archive.** Not chosen for now: it puts archive code and a decoder in the app that runs all day. It may suit publishing, where players run other patches than the developer's.

## Consequences

- Every default action is known, so a voice command can name any of them.
- The table matches the developer's patch. A player on another patch (PTU, say) may see an old default until the table is regenerated.
- The repo gains a tool and a package for it, and the archive format is undocumented, so a game update may break the tool.
