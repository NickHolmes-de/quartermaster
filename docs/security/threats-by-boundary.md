# The Threats, by Boundary

The part of the threat model (`docs/security/threat-model.md`) that runs STRIDE across each trust boundary: the threats of each, scored, with their mitigations in short. "Driving, 3rd" in a row means the third of its phase's list in `docs/security/driving-threats.md`.

L is likelihood, I impact, S the score. The mitigation column is short; the driving threats have theirs in full in "The Driving Threats" in `docs/security/driving-threats.md`.

## B1: The App and the Game's Telemetry Service

The game serves its telemetry over gRPC on `127.0.0.1`, with no authentication. The app reads it while the game runs.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T1 | **Another process answers as the telemetry service**, on its port, and feeds made-up frames that the ledger records | S, T | 1 | 2 | 2 | `[Ledger]` | Only `127.0.0.1`, only while the game runs (GAME-5); a process that can do this runs as the player, accepted (R1) |
| T2 | **Malformed or oversized messages**, from a patch or a bug, crash or hang the client or exhaust its memory, and sessions go unrecorded | T, D | 4 | 2 | 8 | `[Ledger]` | A bound on a message's size (GAME-6); a bad message ends only its connection (GAME-7); what is not recognised is skipped (GAME-10) |
| T3 | **A patch changes a field's meaning**, and the ledger records wrong amounts without noticing | T | 3 | 2 | 6 | `[Ledger]` | Nothing guessed (GAME-10); each raw event names the game version it came from, and raw events are never rewritten, so a fix recomputes the history (DATA-10, DATA-12) |

## B2: The App and the Game's Files

The app tails `Game.log` and, for the bindings, reads the game's archive. Both are the game's, written while the app reads them.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T4 | **Malformed, over-long or truncated log lines**, or the log replaced by a new session's, crash the reader, grow its memory or lose its place | T, D | 4 | 2 | 8 | `[Ledger]` | A bound on a line, and invalid text treated as unrecognised (GAME-8); a truncated or replaced file read again from its start (GAME-9); what is not recognised is skipped (GAME-10) |
| T5 | **The app holds the game's files** so that its writes, its log's rotation or a patch fail | D | 2 | 2 | 4 | `[Ledger]` | Read-only, sharing read, write and delete (GAME-3); nothing written in the game's folders but the missing telemetry lines, appended to `user.cfg` on the player's command (GAME-4) |

## B3: The App and the Game's Process

The app finds the game by its running process. From `[Voice]` it sends actions to the game, as scan codes where telemetry takes none, each on a command the player spoke, matched by a fixed phrase or chosen by the LLM.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T6 | **Easy Anti-Cheat or CIG acts against the account** for something the app does to the game: a handle to its process with more than the least access, a read of its memory, anything loaded into it or hooked, a write into its folders, and from `[Voice]` the key presses it sends | E | 2 | 5 | 10 | `[Ledger]` | Driving, 3rd |
| T7 | **An action is sent without the player's command**: a misheard phrase, the LLM's own choice, a confirmation the player never gave, or text from the game (another player's name, a contract's title) that steers the LLM into an action, a destructive one worst | E, T | 3 | 5 | 15 | `[Voice]` | Driving in `[Voice]`, 1st |
| T8 | **Scan codes reach another window**, when the game is not in front or loses the focus mid-action, or a key is left held when it does | T | 3 | 2 | 6 | `[Voice]` | Sent only while the game's window is in front, checked before each action, every key pressed released (GAME-12) |
| T41 | **One utterance plays a sequence of actions**: the LLM, steered or looping, chooses many actions for one command, or repeats one, which is the macro software CIG's terms forbid (`docs/security/the-game.md` "CIG's Terms") | E | 3 | 5 | 15 | `[Voice]` | Driving in `[Voice]`, 2nd |

## B4: The Console Report and the Terminal

The report is printed in the console, and the player labels an entry the rules cannot place there (`docs/brief.md` "The Ledger"). The app opens no endpoint in `[Ledger]`. What it prints holds text from the game. The numbers T9 to T11, T13 and T14 are retired.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T12 | **Text from the game steers the terminal**: a location, a contract's title or a player's name carries escape sequences or bidirectional controls, which move the cursor, rewrite what the report shows, set the clipboard or reorder a figure | T | 2 | 2 | 4 | `[Ledger]` | Every control character replaced before it is printed (GAME-13) |

## B5: The App and Its Files

The app keeps the ledger, its log and its settings on the PC (`docs/brief.md` "Personal Data"), and the crew member's notebook beside the ledger (ADR 0028). The notebook is kept as the ledger is (DATA-24), so that what answers T15, T18 and T19 for the ledger answers them for it too.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T15 | **The ledger leaves the PC through a sync or backup tool**: kept in Documents, on the Desktop or in the roaming profile, it is copied to a cloud account | I | 4 | 3 | 12 | `[Ledger]` | Driving, 6th |
| T16 | **The app's log holds values**: a frame, a log line, a balance, a name or an exception's message with the input in it; and a log shared to ask for help, in an issue, publishes them | I | 4 | 4 | 16 | `[Ledger]` | Driving, 4th |
| T17 | **The ledger keeps identifiers no feature uses**: whole frames and lines, with the handle, the account IDs and the server addresses, so that every leak of it identifies the player | I | 4 | 3 | 12 | `[Ledger]` | Driving, 7th |
| T18 | **The ledger is corrupted or lost**: a crash or a power cut mid-write, a full disk, two instances writing at once | T, D | 3 | 3 | 9 | `[Ledger]` | Flushed before it counts (DATA-8); a torn record set aside, never fatal (DATA-9); never rewritten (DATA-10); one writer (DATA-11); the disk itself, accepted (R7) |
| T19 | **Another Windows user on the PC reads the app's files** | I | 1 | 3 | 3 | `[Ledger]` | The player's own local folder (DATA-1), its access never widened (DATA-2) |
| T20 | **Malware running as the player** reads or changes everything the app holds, and from `[Voice]` the keys Windows keeps for the player | S, T, I, E | 2 | 4 | 8 | `[Ledger]` | None the app can give: accepted (R1) |
| T37 | **What the player said, or what they were answered, is kept**: a transcript, a request to a cloud service or the LLM's answer, in the app's log, the ledger or an exception's message; and a log shared to ask for help publishes it | I | 4 | 4 | 16 | `[Voice]` | Driving in `[Voice]`, 3rd |

## B6: The Developer's Working Copy and the Outside World

The repo, its commits and its issues are public on GitHub. A Claude session is an outside service too: what it reads leaves the PC.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T21 | **A detail about the developer is published**: a name, a path holding the user's name, the PC's name or a game account's name, in a file, a commit, an issue or a comment | I | 4 | 5 | 20 | `[Ledger]` | Driving, 1st |
| T22 | **The build carries the developer's paths**: the executable's debug directory and its symbols name the source and output paths, which hold the user's name, and a stack trace or the executable shared publishes them | I | 5 | 4 | 20 | `[Ledger]` | Driving, 2nd |
| T23 | **The player's data reaches a Claude session or a commit**: a recording, the ledger or a copy of `Game.log` kept in the working copy, and from `[Voice]` a clip of a voice, or any of them used as a test's sample | I | 4 | 4 | 16 | `[Ledger]` | Driving, 5th |
| T24 | **A secret is committed**: an API key in a settings file, a sample, a test or a script, or typed on a command line and kept in the shell's history | I | 3 | 4 | 12 | `[Voice]` | Driving in `[Voice]`, 4th |
| T25 | **A poisoned package or tool runs code**: on the developer's PC at a restore, a build, a test run or a scan, and, for a package compiled into the executable, on the player's PC whenever the app runs; from `[Voice]`, also a native library or a model file the app loads, such as a local speech model, which native code parses; from `[Install]`, also Velopack's library, compiled into the background app, and its `Update.exe` and installer's stub, which `vpk` packs beside the app | T, E | 2 | 5 | 10 | `[Ledger]` | Driving, 8th |

## B7: The App and Cloud Services

From `[Voice]`: speech-to-text, the LLM and text-to-speech, each called over the internet with a key the player holds. Speech-to-text and text-to-speech run on the PC (ADR 0013, ADR 0015); a threat about a cloud service holds only for those that are cloud ones. What the LLM returns is untrusted input (`docs/security/README.md` "Principles"): its tools are `query`, one SQL `SELECT` over the store's views (ADR 0025, ADR 0035), `ship_build`, which takes no input and gives the code's fixed note until the build model exists (ADR 0040), and the game's actions, and nothing else, so that text that steers it has no way out of the PC but what is spoken to the player.

From `[Crew]`: UEX's whole price tables, downloaded with the player's token at most once a day, on the app's own timer rather than a command the player gives at that moment (ADR 0023, `docs/security/cloud-services.md` "The Price Download"). The tables are kept in the crew member's store, where the LLM's queries and the console read them, so their names reach what is shown and spoken.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T26 | **A field beyond the allow-list is sent** to a cloud service: the handle, an account ID, a server, another player's name | I | 4 | 3 | 12 | `[Voice]` | Driving in `[Voice]`, 6th |
| T27 | **An API key is taken**, from a file, the shell's history, the log, a roaming profile or a backup | I | 3 | 4 | 12 | `[Voice]` | Driving in `[Voice]`, 5th |
| T28 | **The player's voice is captured or sent beyond push-to-talk**: the microphone left open after the release, or by a button that reads held when it is not | I | 2 | 3 | 6 | `[Voice]` | The microphone open only while the button is held, and never past a clip's longest (DATA-14) |
| T29 | **A cloud service fails or bills without bound**: an LLM that keeps calling tools, retries that multiply calls, a request that hangs, a loop that sends utterance after utterance | D | 3 | 3 | 9 | `[Voice]` | Everything works without the LLM (`docs/brief.md` "The LLM's Place"); no retries (CLOUD-3), a time-out on each request and each exchange (CLOUD-4), requests per utterance (CLOUD-5), an output cap (CLOUD-6), exchanges per hour (CLOUD-7), and the service's own spending limit (CLOUD-8) |
| T35 | **An API key is sent to someone other than its service**: a redirect followed with the key's header, a host taken from the settings, or certificate checks turned off while debugging | S, I | 2 | 4 | 8 | `[Voice]` | HTTPS to the host the code names, with Windows' certificate checks and no redirect followed (CLOUD-1) |
| T38 | **The answer spoken misleads the player**: a number the LLM made up, rounded or misread (a sign dropped), or text from the game in its prompt (a contract's title, a faction) that steers what it says, or changes how it is spoken through the text-to-speech's markup | T | 4 | 2 | 8 | `[Voice]` | The code computes and rounds every figure it gives the LLM, and the system prompt asks for each said as given (ADR 0025); a reading whose sign matters given as a word of the code's and a positive figure (`docs/voice-llm-readings.md` "A Reading Whose Sign Matters"); text spoken as plain text, cleaned as the console's is (CLOUD-11). Nothing checks the answer's figures in the app (ADR 0038): `measure-llm` reports each sentence with a figure no result held, so that a change of prompt, model or view that raises the count is seen. What remains: a figure the model works out or misreads is spoken as it wrote it (R15). Impact 2, since a wrong figure costs a trip or a choice in play, and the score, without mitigations as every score is, rests on no check of the answer |
| T40 | **A cloud response is malformed or oversized**, from a change at the service or a fault, and crashes the app or exhausts its memory | T, D | 2 | 1 | 2 | `[Voice]` | A bound on a response, and a bad one ends only its exchange (CLOUD-9) |
| T42 | **A model file `setup` fetches is tampered with or substituted**: a host, its CDN or a redirect serves another file, which native code then parses with the player's rights, or an endless body fills the disk | T, D | 2 | 4 | 8 | `[Voice]` | Fetched only on the player's yes, from the address beside the pin; written up to its pinned size, checked against its SHA-256 before it is kept, and deleted otherwise (CLOUD-12); checked again before each load (DEV-13) |
| T43 | **The UEX token is taken, or sent to someone other than UEX**: from a file, the log or a backup, or by a host taken from the settings or a redirect followed. It spends nothing, but lets someone spend the player's quota or have the token revoked, and names their UEX account | S, I | 2 | 2 | 4 | `[Crew]` | Kept by Windows and set without echo (CLOUD-14); sent only to UEX's API host, over HTTPS with no redirect followed (CLOUD-13) |
| T44 | **Another host answers as UEX**, through a host taken from the settings, a redirect, or certificate checks turned off while debugging, and serves made-up tables that the crew member then reads out | S, T | 1 | 2 | 2 | `[Crew]` | Only UEX's API host, over HTTPS with Windows' certificate checks and no redirect followed (CLOUD-13) |
| T45 | **A table is too large or malformed**, from a change in an API UEX calls a work in progress, or a fault: an endless body fills memory, a broken one crashes the app, or half a table is kept | T, D | 3 | 2 | 6 | `[Crew]` | Read as a stream up to a bound (CLOUD-18); a table kept only whole and checked, and a bad one ending only that day's download (CLOUD-19) |
| T46 | **Text in a table steers what is shown, said or done**: a terminal's, a commodity's or an item's name, written by UEX's contributors, carries control characters into the console, or instructions into an exchange that steer the LLM's answer or an action | T, E | 2 | 5 | 10 | `[Crew]` | Driving in `[Crew]`, 1st |
| T47 | **A request says something about the player**: a query for the place, item or commodity they asked about, a cookie that links one day's download to the next, or a download started as the game starts, which tells UEX when they play | I | 3 | 3 | 9 | `[Crew]` | Whole tables at fixed paths with no parameter, no cookie, and only the app's own timer, never soon after the app starts (CLOUD-15); what UEX keeps of a request, accepted once UEX names it (R16) |
| T48 | **The download runs without bound**: retries, a restart that downloads again, a request that hangs, until UEX's quota is spent or UEX ends the player's access (its terms, 5.7) | D | 3 | 2 | 6 | `[Crew]` | At most one attempt in 24 hours, never retried (CLOUD-16); a time-out on each request (CLOUD-17) |
| T49 | **A price is wrong**: reported late or wrongly by players, or planted, so that the crew member sends the player to a terminal that pays less than it said | T | 4 | 1 | 4 | `[Crew]` | Every answer from the tables says the price is as players reported it, and how old the table is (ADR 0023) |
| T50 | **A query the LLM writes reaches past the views**: it reads a column or a table no view holds, the raw pages under them, or `sqlite_schema`; writes or attaches a file; runs without bound; or passes a figure of its own as the store's | I, T, D | 3 | 3 | 9 | `[Crew]` | A read-only connection, query-only, in defensive mode, with no extension, the schema not trusted and temporary storage in memory; one statement of at most 2 KiB, which SQLite judges read-only and not an `EXPLAIN`; an authorizer that allows only a `SELECT`, the views, the columns they read and a fixed list of functions, and refuses `ATTACH`, every eponymous virtual table and the functions never allowed (ADR 0025, ADR 0032); limits on the columns and the expressions' depth; one select, no compound; a 250 ms bound; a fixed note for each refusal, so that SQLite's message never names a column refused (`docs/crew-member-query.md` "The Query"); each value of the result cleaned by its column's kind. What remains: arithmetic over literals and a wrong measure, which the prompt forbids and nothing in the app stops (ADR 0038); `measure-llm` reports a figure the query wrote rather than the store gave. Impact 3 is the reading past the views, which the connection and the authorizer close; a figure of the query's own is T38's misleading answer, of impact 2, so it raises nothing (R17) |

## B8: The App and the Stream Deck Plugin

From `[FrontEnds]`: the plugin, a separate process, talks to the app over a local channel.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T30 | **A process or a web page drives the app through the plugin's channel**, and sends actions to the game | S, E | 3 | 5 | 15 | `[FrontEnds]` | Driving in `[FrontEnds]`: the endpoint rules, and the plugin authenticated (LOCAL-10) |

## B9: The Build and Those Who Run It

From `[Public]`: the app handed to other players.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T31 | **A tampered build is handed to players**, replaced where it is downloaded or passed on as the app | T | 2 | 5 | 10 | `[Public]` | Driving in `[Public]`: release builds made from a tag and published with their hash (DEV-11); signing, left out for now, decided with publishing (ADR 0045, R19) |
| T32 | **The app reports something about its player**: a crash report, an update check or analytics that carries their data | I | 2 | 4 | 8 | `[Public]` | Nothing sent but to the services the player set up (DATA-16) |

## B10: The Overlay, the App and the Game's Screen

From `[Overlay]`: the UI process, which holds the settings window, the report window and the overlay, takes what it shows from the background app over a named pipe and sends the settings' changes back over it (ADR 0043). The overlay draws its readings in a transparent window kept on top of the game. The settings window hands an API key straight to Credential Manager, never over the pipe (DATA-15).

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T33 | **Another process uses the UI's channel**: reads what it carries, sends the app a change of a setting, or answers as the app and shows the player made-up readings | S, T, I | 2 | 3 | 6 | `[Overlay]` | A named pipe only the player's account can open, created first by the app and opened by the UI only if the player's account made it, with a bound on a message, a version handshake, and no command that acts in the game (LOCAL-11, `docs/app-pipe.md`); a process that can open it runs as the player and can already write the settings file, accepted (R1) |
| T34 | **Easy Anti-Cheat takes the overlay for a cheat's**: a transparent window kept on top of the game is the shape of a cheat's overlay, though it touches nothing of the game | E | 2 | 5 | 10 | `[Overlay]` | Driving in `[Overlay]`: nothing drawn into the game, every click let through, never the focus (GAME-14); the published stance read, and nothing in it objects to such a window or approves one (`docs/security/the-game.md` "A Window Over the Game"); what remains accepted by the developer on #32 (R18) |

## B11: The App and the Player's Devices

From `[Voice]`: the app reads the push-to-talk button, on a HOTAS or the keyboard, itself and never through the game, and captures the microphone while the button is held. Speech-to-text runs on the PC (ADR 0013), so the audio is turned into text there too, by `whisper.cpp` in the app's own process.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T36 | **A recording of the player's voice is kept on disk**: a temporary file handed to the speech-to-text, a clip saved while debugging, or a cache of the speech library's own, which a sync tool, a backup or a Claude session then reaches | I | 4 | 3 | 12 | `[Voice]` | Driving in `[Voice]`, 7th |
| T39 | **The push-to-talk reader sees every key**: reading the keyboard for the button means seeing each key the player types, a password in a browser included, and a reader that keeps, logs or passes them on is a keylogger, and is flagged as one when it hooks the keyboard | I | 2 | 4 | 8 | `[Voice]` | Only the chosen button's state kept, and no low-level hook (DATA-21) |

## B12: The Install, Its Updates and the PC

From `[Install]` (ADR 0045): Velopack's `Setup.exe` installs the app per user into `%LOCALAPPDATA%\MagsApp`, beside the app's data folder. The background app looks for an update at the feed the setting `updateFeed` names, a folder or a URL, at its start and each time the game stops, and downloads it; Velopack's `Update.exe` applies it once the app has exited. Uninstalling runs the app's hook, then deletes the install folder. Two named events let the hook and a second start reach the running app. Nothing signs the feed, its packages or the executables. The packing on the developer's PC is under B6 and B9: T22, T25 and T31.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T51 | **A tampered or substituted package is applied**: whoever can write the feed's folder or its host lists a package of their own, or an older one of the app's with a flaw since fixed, and Velopack's checks pass, since the feed gives the hashes and nothing signs it; the package's code then runs with the player's rights | S, T, E | 2 | 5 | 10 | `[Install]` | Driving in `[Install]`, 1st |
| T52 | **An update comes from a source the player did not choose**: a feed compiled in or left as Velopack's default, a URL read over plain HTTP and changed on the way, a redirect to another host, or certificate checks turned off while debugging | S, T, E | 2 | 5 | 10 | `[Install]` | Driving in `[Install]`, 2nd |
| T53 | **Another account writes the install**: the app installed in a folder another account can write, named at the install, so that a replaced executable or a planted DLL runs as the player | T, E | 1 | 5 | 5 | `[Install]` | Per user, under the local application data, with no elevation and its access never widened (INSTALL-1); the native libraries checked before they are loaded (DEV-13); a process running as the player can replace them anyway, accepted (R1) |
| T54 | **An install, an update or an uninstall reaches the player's data**: the data folder inside the install folder, as Velopack's default pack ID, the app's name, would make it, so that an uninstall deletes the ledger and voice's models; or an uninstall that deletes files while the app writes the ledger | T, D | 4 | 3 | 12 | `[Install]` | Driving in `[Install]`, 4th |
| T55 | **An update stops a session**: applied as soon as it is downloaded, or by Velopack's own apply at start, while the game runs, so that the recording stops | D | 4 | 2 | 8 | `[Install]` | Applied only while the game isn't running, at the app's start or on the player's click, never by Velopack's own apply (INSTALL-11) |
| T56 | **The update check tells its host when the player plays**: a check at the app's start and at each game's stop gives a host that is not the player's own the PC's address and the times play ends, and an identifier in the request links one check to the next | I | 3 | 3 | 9 | `[Public]` | Nothing in a request but the installed version and what picks the package (INSTALL-13, DATA-16); a feed on another's host read on the app's own timer (INSTALL-14). Until publishing, only the developer names a feed, their own |
| T57 | **Another process uses the app's named events**: sets Quit and stops the recording, sets Show again and again, or makes the events first and holds them | S, D | 1 | 2 | 2 | `[Install]` | In the player's session's namespace with the access Windows gives the player's account, made by the app, which waits on none another process made first, and each doing only what a click in the tray does (LOCAL-12); a process that can set them runs as the player, accepted (R1) |
| T58 | **Uninstalling leaves the app started at each logon**: the Run key's value names an executable that is gone, which Windows then fails to start, or starts whatever is put at its path later | E, D | 2 | 1 | 2 | `[Install]` | The uninstall hook deletes the value when it names this install (INSTALL-5); the path is in the player's own folder, which only a process running as the player can write, accepted (R1) |
| T59 | **The installer fetches and runs the Visual C++ runtime**: when the runtime is missing, Velopack downloads Microsoft's installer and runs it, with elevation | T, E | 1 | 5 | 5 | `[Install]` | Only when the runtime is missing; Windows asks for the elevation and shows the installer's publisher, Microsoft, so that the player can refuse another's (INSTALL-1) |
| T60 | **A feed exhausts the disk, or the checks run without bound**: an endless or oversized package or feed file, or a check that fails and is retried at once | D | 2 | 2 | 4 | `[Install]` | The feed's file read up to a bound, a package written no further than its size, and no retry before the next start or game's stop (INSTALL-8) |
| T61 | **A log names the install's or the feed's path**: the app's or Velopack's own; the local application data's path, and a feed in a folder of the developer's, hold the account's name, and a log shared to ask for help publishes it | I | 3 | 4 | 12 | `[Install]` | Driving in `[Install]`, 3rd; Velopack's own log, accepted (R21) |
