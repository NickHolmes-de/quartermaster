# Quartermaster: The Documents

Read only what a task names or needs.

- [The Brief](brief.md): what the app is for, the test every feature must pass, its phases, what is decided and carried over from the earlier project, its requirements (running on its own, the ledger and its console report, derived readings, the overlay, voice, the LLM's place, personal data), the starting point, and the open points.
- [The Background App](app.md): one executable as both the background app and the console commands, the single instance and starting with Windows, the tray icon and its menu, its states, how its parts are wired, the projects the code is split into and what each references, where its files live and how the ledger's file is shared, the settings, the app's log, how it shuts down, how it is measured against its targets, and the `report` and `label` commands.
- [The Ledger](ledger.md): the principles of the record, its file and how its format changes, the raw events and the context each carries, what is never kept, the sessions, entries, fuel and contracts derived from them, the runs, a contract's faction, running costs, the question for an unplaced entry and its labels, spending kept apart, the legs between stops, their routes and what spoils one, the measures (the fuel between stops and the fuel a leg usually takes among them) and recomputing, crashes and gaps, what the recorder needs from the game, and what the first recorded session showed.
- [The Game](game.md): how the app finds the game's folder and channel, the game-state layer (signals, readings and the sources' trust), and the telemetry code that feeds it.
- [The Game's Telemetry](telemetry.md): how the game's local telemetry service is switched on, what it streams, the actions it takes, how its definitions are found, and which signals and readings the app takes from it, and how to record a session and summarise it without personal data.
- [The Game Log](game-log.md): the lines of `Game.log` the app reads and what each means, how it tails the file, the lines not to parse, what the log does not show, and the personal data it holds.
- [Decisions](adr/README.md): the ADRs, one line each.
- [Security](security/README.md): how a security requirement is written and tagged, the phases, the secret scan, the privacy scan and the starting point, with the threat model, the requirements documents (the player's data, local endpoints, the game, cloud services, development) and the record of requirements met beside it.

Known shortcomings and open questions are GitHub issues (labels `limitation` and `question`), each naming the document it concerns.
