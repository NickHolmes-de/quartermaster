# Accept Velopack's Force-Stop at Uninstall, and Drop the Uninstall Hook's Quit

## Status

Folded into docs/app-install.md "Uninstalling", 2026-12-10.

## Context

ADR 0045 has the uninstall hook set `Local\Mags.Quit` and wait for the background app's mutex, for at most 20 of Velopack's 30 seconds, so that no write to the ledger is cut off. This ADR replaces that point, the hook's first bullet, and nothing else of ADR 0045.

An uninstall run through an install (#580) showed otherwise. Velopack 1.2.161's `Update.exe --uninstall` force-stops every process running from the install folder, then runs the hook, and waits for it for 60 seconds, not 30. So the hook's Quit finds the installed app already killed (#581). Velopack's main branch, 1.3.x, still force-stops first, so no newer version fixes it, and Velopack offers no hook that runs before the force-stop.

A kill loses what a crash loses: the batch of records not yet written, seconds of play, and at most one torn record, which the ledger sets aside (DATA-9). It can also leave a key down in the game, as a crash can. The player uninstalls rarely, and seldom during play.

The hook's Quit now reaches only a copy run beside the install, from `artifacts/publish/`, which isn't being uninstalled and which it would quit for nothing.

The developer chose this in the session that worked #581.

## Decision

**An uninstall stops the background app as a crash does, and the uninstall hook only deletes the Run key's value.**

- Velopack's force-stop is accepted. INSTALL-4 states what holds: an uninstall loses at most what a crash loses, with DATA-9 the mitigation.
- The uninstall hook deletes the Run key's value when it names this install (INSTALL-5), and nothing else. It neither sets Quit nor waits for the app.
- The named event `Local\Mags.Quit` goes, since nothing else sets it. The background app keeps `Local\Mags.Show`.

## Alternatives

- **Take over Windows' uninstall entry**: the app rewrites the entry's `UninstallString` to run `Mags.exe` first, which quits the running app, waits, then starts `Update.exe --uninstall`. It meets the old INSTALL-4, but edits a registry entry Velopack owns and writes again, so it breaks whenever Velopack changes how it writes it, for a loss of seconds of records at a rare moment.
- **Keep the hook's Quit for a later Velopack that runs the hook first**: none does, and until one does the Quit only stops a copy beside the install, and keeps an event another process could set (T57).
- **Ask Velopack upstream to run the hook before the force-stop**: worth doing, but not a fix the app can rely on. A version that does would be a new ADR.

## Consequences

- An uninstall while the app records can lose the last batch and leave one torn record, which the next load of a reinstall sets aside.
- One named event fewer: T57's Quit, a way for another process to stop the recording, is gone.
- The hook is simpler and has nothing to wait for, so it ends at once, well inside Velopack's 60 seconds.
- `docs/security/install-and-update.md` INSTALL-3 and INSTALL-4, `docs/security/local-endpoints.md` LOCAL-12, `docs/app.md` "The Process" and `docs/app-install.md` "Uninstalling" follow.
