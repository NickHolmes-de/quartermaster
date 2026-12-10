# Make Voice Part of the Running App, with No Switch

## Status

Accepted, 2026-12-03. Its "No switch" point is superseded by 0054. Folded into docs/voice.md "Loading Voice", 2026-12-10.

## Context

The developer decided this on 2026-12-03, after reading #380's recommendation that SQLite be "loaded only while voice is on … so that the app without voice keeps its targets".

The player switches voice on and off from the tray. Voice's models are loaded at switch-on and freed at switch-off, so that the app keeps its targets without voice: under 30 MB working set and under 0.5 % of one core (`docs/brief.md` "Runs on Its Own"). ADR 0013 decided this for the speech-to-text in its "Loaded only while voice is on" point, and ADR 0017 for the speaking voice. This ADR replaces that point of 0013, and 0017 in full.

- **The target is Phase 1's**, from when the app was a ledger. The brief already says the app is of little use without its voice, and the developer's view is that it is a voice app, in and out: voice is on whenever the app runs.
- **The switch has spread.** It is the tray's "Voice" item and its setting, `PushToTalk`'s switch-on and switch-off, the voice sessions that drop an utterance from one that ended, and `Speaker.Start` and `Stop`. It also gates the places' store (`PlacesStatus`), the callout clock, the trip's fuel check and the debriefs, and the `-WithVoice` mode of `scripts/measure.ps1`. ADRs 0025 and 0026, still proposed, were about to gate SQLite and the store on it too. Each feature pays for it again.
- **"Voice" is ambiguous.** The switch turns the listening, the speaking and the LLM off together. Each of them already has a control of its own: push-to-talk listens only while its button is held, and the tray's "Callouts" and "Debriefs" items and "mute callouts" silence what is said unasked. The switch adds only a way to free memory.
- **Freeing leaks.** ADR 0017 found that the speaking voice's libraries keep about 50 MB after each free, so a switch-off doesn't give all the memory back anyway.

## Decision

**Voice is part of the running app: its models load as the app starts and stay loaded until it exits, and the player has no switch for it.**

- **Loaded at start-up**, on a worker thread after the recorder has started, so that recording never waits for it. This covers the speech-to-text's model, the speaking voice and anything that only voice reads, such as the store of places.
- **Held until the app exits.** Nothing of voice is freed and loaded again within a run, so that memory never grows (ADR 0017's reason, which holds).
- **No switch**: no "Voice" item in the tray and no setting for it. Push-to-talk is what gates the listening. The tray's "Callouts" and "Debriefs" items and "mute callouts" are what silence the speaking that nobody asked for. An answer is spoken only when the player asks.
- **A failure is a status, not a mode.** No button picked, a file missing or failing its check, a model failing to load, and the microphone denied are named on the tray's voice line, as today. The rest of the app runs and the ledger records. Voice is tried again when the settings change and from a "Try again" item on that line, so that fixing the cause needs no restart.
- **One set of targets**, measured with voice loaded:
  - memory flat over a session;
  - few garbage collections;
  - under 0.5 % of one core while recording.

  The working set is about 720 MB for the two models, which is voice's accepted cost. A feature that adds to it says by how much in its ADR or document. The 30 MB target without voice goes.

## Alternatives

- **Keeping the switch**, as ADRs 0013 and 0017 have it. Not chosen: every feature would be gated on a mode, for a target the app no longer has, behind a name that doesn't say whether it means listening or speaking.
- **Loading voice when the game first starts**, and holding it until the app exits. It would keep the 720 MB off the PC on days the game isn't played, still loading only once. Not chosen: it is a gate again, since a question about the ledger or a debrief before the game starts would find no voice. A player who wants the memory back quits the app from the tray.
- **Separate switches for listening and speaking.** Not chosen: push-to-talk and the silencing items already are those controls. Either half switched off alone would leave most of the memory loaded.

## Consequences

- The app holds about 720 MB from start to exit, on days without the game too. A player who wants it back quits the app.
- The switch's code goes: the tray item and its setting, switch-on and switch-off in `PushToTalk` and `Speaker`, the voice sessions, the voice gates in `PlacesStatus`, `CalloutClock`, `TripFuelCheck` and the debriefs, and `measure.ps1`'s `-WithVoice`. The 50 MB left after a switch-off (ADR 0017) goes with it. #369 plans the removal as tasks. Until those tasks are done, the code, `docs/voice.md` and `docs/app.md` describe the switch as it still is.
- The callouts still need the game running and the player in the universe, which is a fact of play, not a mode.
- `docs/acceptance.md` uses the switch in its set-up and in steps 57, 58, 59 and 75. When the switch goes, "switch voice off and on" becomes a restart of the app, and step 59's measure with voice off has nothing left to measure. The list is frozen against new checks, so how those steps are reworded is the developer's call when the switch goes.
- `docs/brief.md` "Runs on Its Own" states the one set of targets.
- SQLite and the crew member's store load with the app, not with voice (ADRs 0025 and 0026, #380).
