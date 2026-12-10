# Hold the UI Process to Targets of Its Own Beside the Game

## Status

Folded into docs/app-measuring.md "The UI Executable" and docs/overlay.md "Its Memory and CPU", 2026-12-10.

## Context

ADR 0043 gives the UI process targets of its own, proposed from the overlay's measurements beside the game, since the overlay runs for a whole game session beside it, and names Direct2D and DirectWrite as the overlay's fallback if Avalonia's overlay costs more than the developer accepts. The background app's targets (`docs/brief.md` "Runs on Its Own") don't fit the UI as they stand: its working set is Avalonia's and Skia's, not voice's, and it writes no log from which to count collections.

What #561 measured on the developer's PC, with the overlay's placeholder shown and the game running for part of the time (`docs/app-measuring.md` "The UI Executable"):

- `measure.ps1 -Ui -Minutes 10 -WarmupMinutes 1`: working set peak 95.5 MB, average 84.6 MB; CPU 0.22 % of one core; the private bytes grew 65.8 MB, last quarter on first, which the growth rule calls growth.
- Six minutes after it, sampled every 10 seconds with the game running: working set 95.2 to 95.4 MB, private bytes 190.2 to 190.3 MB, flat, and about 0.1 s of CPU, near 0.03 % of one core.

So the growth was one step to a level that then held, not a climb (#564 looks into the step).

## Decision

**The UI process, with the overlay shown beside the game, is held to memory that does not grow once the overlay has settled, under 0.5 % of one core while its reading does not change, and a working set of at most 150 MB; Avalonia stays the overlay's renderer while it meets them.**

- **The memory**: judged by `measure.ps1`'s growth rule, as the background app's is, after a warm-up of 5 minutes from the overlay's first frame over the game, so that the step as it first draws over the game is not counted, and over at least 30 minutes.
- **The CPU**: under 0.5 % of one core, the background app's own target, since the two run beside the game together. A reading that changes, as later readings will, may spend more; each such reading says what it costs when it is added.
- **The working set**: at most 150 MB, the measured 95 MB with room for the report window's and later readings' controls, so that the UI stays small beside voice's 720 MB. Unlike the background app's, it has a target, since the UI holds no model whose size is an accepted cost.
- **The collections are not judged**, since the UI writes no log. A log for the UI is the work that would judge them.
- **Missed**, a target is filed as a `bug` with `measure.ps1`'s line; one that Avalonia can't meet is the case for the Direct2D fallback (ADR 0043).
- `measure.ps1 -Ui` judges these targets once this ADR is accepted.

## Alternatives

- **The background app's targets unchanged**, with no working set target. Not chosen: the UI's working set is not an accepted cost as voice's is, and a target keeps it from creeping as windows are added.
- **No warm-up beyond the script's 2 minutes.** Not chosen: the step as the overlay first draws over the game would read as growth in every run, and hide a real climb only by luck.
- **A tighter working set, such as 100 MB.** Not chosen: it leaves no room for the report window, which the same process shows.
- **Direct2D for the overlay now.** Not chosen: Avalonia's overlay already costs little beside the game, and one framework for every window is ADR 0043's choice.

## Consequences

- `measure.ps1 -Ui` gains the CPU's and the working set's verdicts, and a default warm-up of 5 minutes, once this is accepted.
- `docs/app-measuring.md` "The UI Executable" states these targets, and `docs/brief.md` "Runs on Its Own" names them beside the background app's.
- The Direct2D fallback is not built unless a target is missed.
- Every reading the overlay later shows is measured against them.
