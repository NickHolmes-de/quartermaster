# Threat Model

What the project must defend, against whom, and which threats drive the rest of `docs/security/`. It runs STRIDE (spoofing, tampering, repudiation, information disclosure, denial of service, elevation of privilege) across each trust boundary, scores each threat, and ranks them; those that score highest are the driving threats, each with its mitigation and what remains of it accepted as a risk.

Threats are `T` and accepted risks `R`, numbered so that other documents can cite them, and a number is never reused. This document holds no requirements of its own: a mitigation cites the requirements that carry it (`DATA-1`), in the documents `docs/security/README.md` "Documents" lists.

## Method

Each threat is scored by likelihood and impact, each from 1 to 5, and its score is their product. A threat is scored as it would stand in the last phase with none of the mitigations, so that the score says what the mitigation is for. The "From" column gives the phase the threat begins in, when its actor can first carry it out, which is the latest phase its mitigation's requirements may be tagged with.

| | Likelihood | Impact |
|---|---|---|
| 1 | Rare: needs someone who aims at this app or its player, with skill and a reason | Nuisance: a wrong reading or a restart, nothing lasting |
| 2 | Unlikely: needs a mistake that a check is there to catch, or an attack aimed at local tools of this kind | Minor: sessions unrecorded, or the report wrong until it is recomputed from the raw events |
| 3 | Possible: a mistake with no check against it, or a known attack on local endpoints; expected over the app's life | Serious: the ledger's history lost or wrong beyond recompute, the player's data reaching one party it was not meant for, or a bill well beyond what the player expected |
| 4 | Likely: the natural way to build or work, unless something stops it; expected within a year of its phase | Severe: the player's data or a detail of the developer's PC published, or an API key taken |
| 5 | Expected: what happens by default, or what tools and people do routinely; expected within weeks | Critical: the game account sanctioned or lost, code run on the PC by someone else, or the developer named in public |

The driving threats are those scoring 12 or more, and every threat of impact 5 whose likelihood is 2 or more, since a critical outcome is not made acceptable by being unlikely. Under each boundary, a STRIDE letter with no line was considered and found nothing beyond the lines given. Repudiation has no line anywhere: the app has one user, who is also the only one who could deny an entry.

Threats that begin in `[Ledger]`, `[Voice]` and `[Crew]` are scored in full. Those of later phases are a line each, scored so that their rank is known, and are written in full when their phase is planned (`docs/security/README.md` "How a Requirement Is Written").

## Assets

Ranked, the first the most important.

1. **The developer's privacy**: the repo, its issues and its commits are public, and what is published there is copied and can't be taken back. A name, a path holding the user's name, the PC's name or a game account's name ties the developer to everything the repo holds.
2. **The game account's standing**: the player's account, with its ships and years of play. A sanction from Easy Anti-Cheat or under CIG's terms costs everything the account holds, and pointing at the code is no appeal.
3. **The PC the app runs on**: the app runs as the player, so a flaw that runs someone else's code in it, or in the developer's build, reaches every file the player has.
4. **The player's ledger and data at rest**: years of sessions, with balances, ships, fuel, contracts and their factions, and the zones travelled between, and on 5.0 locations; and beside it the crew member's notebook (ADR 0028), with what the player owns, where they store it and what they plan. Its loss costs history that no recompute brings back; its disclosure says when, where and how the player plays.
5. **The player's voice and words**, from `[Voice]`: what they say while push-to-talk is held, as audio and as text, and the answers they hear. A recording of a voice identifies its speaker as a name does.
6. **The API keys**, from `[Voice]`: each spends the player's money with a cloud service, and is worth taking for that. From `[Crew]`, also the player's UEX token, which spends nothing but names their UEX account and holds its quota.

## Actors

| Actor | Motive | Typical attacks | Threats | From |
|---|---|---|---|---|
| **The developer's own mistakes** | None: the developer is the only insider, and their likeliest harm is an accident | A path or a name pasted into an issue or a sample, a frame logged while debugging, a recording left in the working copy or read into a Claude session, a file opened without sharing, a package added in a hurry; from `[Voice]`, a transcript logged or a clip written to disk while debugging, a key typed on a command line, a field added to a request in a hurry; from `[Crew]`, a host for UEX taken from the settings, or certificate checks turned off while debugging | T5, T8, T16, T17, T18, T21, T22, T23, T24, T25, T26, T32, T35, T36, T37, T39, T43, T44 | `[Ledger]` |
| **Readers of the public repo** | Anything they can use: who the developer is, a key to spend | Reading and scraping the repo, its history and its issues; bots that harvest committed secrets within minutes | T21, T22, T24 | `[Ledger]` |
| **The game, through its updates and its text** | None: it changes as it pleases, and carries text that other players chose | A patch that changes the telemetry or the log's lines; other players' names, and on 5.0 contract titles, in what the app reads, and from `[Voice]` in what the LLM is sent | T2, T3, T4, T7, T12, T38 | `[Ledger]` |
| **Easy Anti-Cheat and CIG's terms** | The game's integrity: they judge a tool by what it does to the game | Detecting handles to the game's process, injection and synthetic input; flagging windows drawn over the game; sanctions under the terms, macro software among them | T6, T7, T34, T41 | `[Ledger]` |
| **The LLM** | None: it writes what is likely, not what is true, and follows text it is given | A number it made up or rounded, a tool it was not offered, many tool calls where one was asked for, an answer or a choice steered by text from the game | T7, T29, T38, T41 | `[Voice]` |
| **Web pages in the player's browser** | The player's data, or a way into the app | DNS rebinding, cross-site requests, scanning the ports of `127.0.0.1` | T30 | `[FrontEnds]` |
| **Other local processes and users** | Whatever the app holds; most are not after it at all | Connecting to a local channel, reading files, answering as the telemetry service; malware running as the player | T1, T19, T20, T27, T30, T33 | `[Ledger]` |
| **Sync and backup tools** | None: they copy whatever lies in the folders they manage | OneDrive's backup of Documents and Desktop, a roaming profile, a cloud backup | T15 | `[Ledger]` |
| **The supply chain** | Reaching many machines through one dependency | A poisoned or typo-squatted package, a tampered download of a tool, a tampered build handed to players | T25, T31 | `[Ledger]` |
| **Cloud services** | Their own: they keep and use what they are sent | Retention, training on what is sent, a breach of their own, a bill, a response the app did not expect; from `[Crew]`, UEX's tables, with names its contributors wrote and prices players reported, and an API that changes | T26, T28, T29, T40, T45, T46, T47, T48, T49 | `[Voice]` |

## The Threats, by Boundary

L is likelihood, I impact, S the score. The mitigation column is short; the driving threats have theirs in full in "The Driving Threats".

### B1: The App and the Game's Telemetry Service

The game serves its telemetry over gRPC on `127.0.0.1`, with no authentication. The app reads it while the game runs.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T1 | **Another process answers as the telemetry service**, on its port, and feeds made-up frames that the ledger records | S, T | 1 | 2 | 2 | `[Ledger]` | Only `127.0.0.1`, only while the game runs (GAME-5); a process that can do this runs as the player, accepted (R1) |
| T2 | **Malformed or oversized messages**, from a patch or a bug, crash or hang the client or exhaust its memory, and sessions go unrecorded | T, D | 4 | 2 | 8 | `[Ledger]` | A bound on a message's size (GAME-6); a bad message ends only its connection (GAME-7); what is not recognised is skipped (GAME-10) |
| T3 | **A patch changes a field's meaning**, and the ledger records wrong amounts without noticing | T | 3 | 2 | 6 | `[Ledger]` | Nothing guessed (GAME-10); each raw event names the game version it came from, and raw events are never rewritten, so a fix recomputes the history (DATA-10, DATA-12) |

### B2: The App and the Game's Files

The app tails `Game.log` and, for the bindings, reads the game's archive. Both are the game's, written while the app reads them.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T4 | **Malformed, over-long or truncated log lines**, or the log replaced by a new session's, crash the reader, grow its memory or lose its place | T, D | 4 | 2 | 8 | `[Ledger]` | A bound on a line, and invalid text treated as unrecognised (GAME-8); a truncated or replaced file read again from its start (GAME-9); what is not recognised is skipped (GAME-10) |
| T5 | **The app holds the game's files** so that its writes, its log's rotation or a patch fail | D | 2 | 2 | 4 | `[Ledger]` | Read-only, sharing read, write and delete (GAME-3); nothing written in the game's folders but the missing telemetry lines, appended to `user.cfg` on the player's command (GAME-4) |

### B3: The App and the Game's Process

The app finds the game by its running process. From `[Voice]` it sends actions to the game, as scan codes where telemetry takes none, each on a command the player spoke, matched by a fixed phrase or chosen by the LLM.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T6 | **Easy Anti-Cheat or CIG acts against the account** for something the app does to the game: a handle to its process with more than the least access, a read of its memory, anything loaded into it or hooked, a write into its folders, and from `[Voice]` the key presses it sends | E | 2 | 5 | 10 | `[Ledger]` | Driving, 3rd |
| T7 | **An action is sent without the player's command**: a misheard phrase, the LLM's own choice, a confirmation the player never gave, or text from the game (another player's name, a contract's title) that steers the LLM into an action, a destructive one worst | E, T | 3 | 5 | 15 | `[Voice]` | Driving in `[Voice]`, 1st |
| T8 | **Scan codes reach another window**, when the game is not in front or loses the focus mid-action, or a key is left held when it does | T | 3 | 2 | 6 | `[Voice]` | Sent only while the game's window is in front, checked before each action, every key pressed released (GAME-12) |
| T41 | **One utterance plays a sequence of actions**: the LLM, steered or looping, chooses many actions for one command, or repeats one, which is the macro software CIG's terms forbid (`docs/security/the-game.md` "CIG's Terms") | E | 3 | 5 | 15 | `[Voice]` | Driving in `[Voice]`, 2nd |

### B4: The Console Report and the Terminal

The report is printed in the console, and the player labels an entry the rules cannot place there (`docs/brief.md` "The Ledger"). The app opens no endpoint in `[Ledger]`. What it prints holds text from the game. The numbers T9 to T11, T13 and T14 are retired.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T12 | **Text from the game steers the terminal**: a location, a contract's title or a player's name carries escape sequences or bidirectional controls, which move the cursor, rewrite what the report shows, set the clipboard or reorder a figure | T | 2 | 2 | 4 | `[Ledger]` | Every control character replaced before it is printed (GAME-13) |

### B5: The App and Its Files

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

### B6: The Developer's Working Copy and the Outside World

The repo, its commits and its issues are public on GitHub. A Claude session is an outside service too: what it reads leaves the PC.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T21 | **A detail about the developer is published**: a name, a path holding the user's name, the PC's name or a game account's name, in a file, a commit, an issue or a comment | I | 4 | 5 | 20 | `[Ledger]` | Driving, 1st |
| T22 | **The build carries the developer's paths**: the executable's debug directory and its symbols name the source and output paths, which hold the user's name, and a stack trace or the executable shared publishes them | I | 5 | 4 | 20 | `[Ledger]` | Driving, 2nd |
| T23 | **The player's data reaches a Claude session or a commit**: a recording, the ledger or a copy of `Game.log` kept in the working copy, and from `[Voice]` a clip of a voice, or any of them used as a test's sample | I | 4 | 4 | 16 | `[Ledger]` | Driving, 5th |
| T24 | **A secret is committed**: an API key in a settings file, a sample, a test or a script, or typed on a command line and kept in the shell's history | I | 3 | 4 | 12 | `[Voice]` | Driving in `[Voice]`, 4th |
| T25 | **A poisoned package or tool runs code**: on the developer's PC at a restore, a build, a test run or a scan, and, for a package compiled into the executable, on the player's PC whenever the app runs; from `[Voice]`, also a native library or a model file the app loads, such as a local speech model, which native code parses | T, E | 2 | 5 | 10 | `[Ledger]` | Driving, 8th |

### B7: The App and Cloud Services

From `[Voice]`: speech-to-text, the LLM and text-to-speech, each called over the internet with a key the player holds. Speech-to-text and text-to-speech run on the PC (ADR 0013, ADR 0015); a threat about a cloud service holds only for those that are cloud ones. What the LLM returns is untrusted input (`docs/security/README.md` "Principles"): its tools are the ledger's queries, the game's readings and its actions, and, from `[Crew]`, `query`, one SQL `SELECT` over the store's views (ADR 0025), and nothing else, so that text that steers it has no way out of the PC but what is spoken to the player.

From `[Crew]`: UEX's whole price tables, downloaded with the player's token at most once a day, on the app's own timer rather than a command the player gives at that moment (ADR 0023, `docs/security/cloud-services.md` "The Price Download"). The tables are kept in the crew member's store, where the LLM's queries and the console read them, so their names reach what is shown and spoken.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T26 | **A field beyond the allow-list is sent** to a cloud service: the handle, an account ID, a server, another player's name | I | 4 | 3 | 12 | `[Voice]` | Driving in `[Voice]`, 6th |
| T27 | **An API key is taken**, from a file, the shell's history, the log, a roaming profile or a backup | I | 3 | 4 | 12 | `[Voice]` | Driving in `[Voice]`, 5th |
| T28 | **The player's voice is captured or sent beyond push-to-talk**: the microphone left open after the release, or by a button that reads held when it is not | I | 2 | 3 | 6 | `[Voice]` | The microphone open only while the button is held, and never past a clip's longest (DATA-14) |
| T29 | **A cloud service fails or bills without bound**: an LLM that keeps calling tools, retries that multiply calls, a request that hangs, a loop that sends utterance after utterance | D | 3 | 3 | 9 | `[Voice]` | Everything works without the LLM (`docs/brief.md` "The LLM's Place"); no retries (CLOUD-3), a time-out on each request and each exchange (CLOUD-4), requests per utterance (CLOUD-5), an output cap (CLOUD-6), exchanges per hour (CLOUD-7), and the service's own spending limit (CLOUD-8) |
| T35 | **An API key is sent to someone other than its service**: a redirect followed with the key's header, a host taken from the settings, or certificate checks turned off while debugging | S, I | 2 | 4 | 8 | `[Voice]` | HTTPS to the host the code names, with Windows' certificate checks and no redirect followed (CLOUD-1) |
| T38 | **The answer spoken misleads the player**: a number the LLM made up or rounded, or text from the game in its prompt (a contract's title, a faction) that steers what it says, or changes how it is spoken through the text-to-speech's markup | T | 4 | 2 | 8 | `[Voice]` | The LLM never does the arithmetic (`docs/brief.md` "The LLM's Place"); an answer whose number no query gave is not spoken (CLOUD-10); text spoken as plain text, cleaned as the console's is (CLOUD-11) |
| T40 | **A cloud response is malformed or oversized**, from a change at the service or a fault, and crashes the app or exhausts its memory | T, D | 2 | 1 | 2 | `[Voice]` | A bound on a response, and a bad one ends only its exchange (CLOUD-9) |
| T42 | **A model file `setup` fetches is tampered with or substituted**: a host, its CDN or a redirect serves another file, which native code then parses with the player's rights, or an endless body fills the disk | T, D | 2 | 4 | 8 | `[Voice]` | Fetched only on the player's yes, from the address beside the pin; written up to its pinned size, checked against its SHA-256 before it is kept, and deleted otherwise (CLOUD-12); checked again before each load (DEV-13) |
| T43 | **The UEX token is taken, or sent to someone other than UEX**: from a file, the log or a backup, or by a host taken from the settings or a redirect followed. It spends nothing, but lets someone spend the player's quota or have the token revoked, and names their UEX account | S, I | 2 | 2 | 4 | `[Crew]` | Kept by Windows and set without echo (CLOUD-14); sent only to UEX's API host, over HTTPS with no redirect followed (CLOUD-13) |
| T44 | **Another host answers as UEX**, through a host taken from the settings, a redirect, or certificate checks turned off while debugging, and serves made-up tables that the crew member then reads out | S, T | 1 | 2 | 2 | `[Crew]` | Only UEX's API host, over HTTPS with Windows' certificate checks and no redirect followed (CLOUD-13) |
| T45 | **A table is too large or malformed**, from a change in an API UEX calls a work in progress, or a fault: an endless body fills memory, a broken one crashes the app, or half a table is kept | T, D | 3 | 2 | 6 | `[Crew]` | Read as a stream up to a bound (CLOUD-18); a table kept only whole and checked, and a bad one ending only that day's download (CLOUD-19) |
| T46 | **Text in a table steers what is shown, said or done**: a terminal's, a commodity's or an item's name, written by UEX's contributors, carries control characters into the console, or instructions into an exchange that steer the LLM's answer or an action | T, E | 2 | 5 | 10 | `[Crew]` | Driving in `[Crew]`, 1st |
| T47 | **A request says something about the player**: a query for the place, item or commodity they asked about, a cookie that links one day's download to the next, or a download started as the game starts, which tells UEX when they play | I | 3 | 3 | 9 | `[Crew]` | Whole tables at fixed paths with no parameter, no cookie, and only the app's own timer, never soon after the app starts (CLOUD-15); what UEX keeps of a request, accepted once UEX names it (R16) |
| T48 | **The download runs without bound**: retries, a restart that downloads again, a request that hangs, until UEX's quota is spent or UEX ends the player's access (its terms, 5.7) | D | 3 | 2 | 6 | `[Crew]` | At most one attempt in 24 hours, never retried (CLOUD-16); a time-out on each request (CLOUD-17) |
| T49 | **A price is wrong**: reported late or wrongly by players, or planted, so that the crew member sends the player to a terminal that pays less than it said | T | 4 | 1 | 4 | `[Crew]` | Every answer from the tables says the price is as players reported it, and how old the table is (ADR 0023) |
| T50 | **A query the LLM writes reaches past the views**: it reads a column or a table no view holds, the raw pages under them, or `sqlite_schema`; writes or attaches a file; runs without bound; or passes a figure of its own as the store's | I, T, D | 3 | 3 | 9 | `[Crew]` | A read-only connection, query-only, in defensive mode, with no extension, the schema not trusted and temporary storage in memory; one statement of at most 2 KiB, which SQLite judges read-only and not an `EXPLAIN`; an authorizer that allows only a `SELECT`, the views, the columns they read and a fixed list of functions, and refuses `ATTACH`, every eponymous virtual table and the functions never allowed (ADR 0025, ADR 0032); limits on the columns and the expressions' depth; one select, no compound; a 250 ms bound; a fixed note for each refusal, so that SQLite's message never names a column refused (`docs/crew-member.md` "The Query"); each value of the result cleaned by its column's kind; a computed value equal to a number in the query's text not allowed (CLOUD-10). What remains: arithmetic over literals and a wrong measure, which the prompt forbids and the measure set looks for |

### B8: The App and the Stream Deck Plugin

From `[FrontEnds]`: the plugin, a separate process, talks to the app over a local channel.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T30 | **A process or a web page drives the app through the plugin's channel**, and sends actions to the game | S, E | 3 | 5 | 15 | `[FrontEnds]` | Driving in `[FrontEnds]`: the endpoint rules, and the plugin authenticated (LOCAL-10) |

### B9: The Build and Those Who Run It

From `[Public]`: the app handed to other players.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T31 | **A tampered build is handed to players**, replaced where it is downloaded or passed on as the app | T | 2 | 5 | 10 | `[Public]` | Driving in `[Public]`: release builds made from a tag and published with their hash (DEV-11) |
| T32 | **The app reports something about its player**: a crash report, an update check or analytics that carries their data | I | 2 | 4 | 8 | `[Public]` | Nothing sent but to the services the player set up (DATA-16) |

### B10: The Overlay, the App and the Game's Screen

From `[Overlay]`: the overlay's process takes its readings from the background app over a local channel, and draws them in a transparent window kept on top of the game.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T33 | **Another process reads the readings through the overlay's channel**, or answers as the app and shows the player made-up ones | S, I | 2 | 3 | 6 | `[Overlay]` | Reachable only by the player's own processes, readings out only (LOCAL-11) |
| T34 | **Easy Anti-Cheat takes the overlay for a cheat's**: a transparent window kept on top of the game is the shape of a cheat's overlay, though it touches nothing of the game | E | 2 | 5 | 10 | `[Overlay]` | Driving in `[Overlay]`: nothing drawn into the game, every click let through, never the focus (GAME-14); the published stance read before the phase (#32) |

### B11: The App and the Player's Devices

From `[Voice]`: the app reads the push-to-talk button, on a HOTAS or the keyboard, itself and never through the game, and captures the microphone while the button is held. Speech-to-text runs on the PC (ADR 0013), so the audio is turned into text there too, by `whisper.cpp` in the app's own process.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T36 | **A recording of the player's voice is kept on disk**: a temporary file handed to the speech-to-text, a clip saved while debugging, or a cache of the speech library's own, which a sync tool, a backup or a Claude session then reaches | I | 4 | 3 | 12 | `[Voice]` | Driving in `[Voice]`, 7th |
| T39 | **The push-to-talk reader sees every key**: reading the keyboard for the button means seeing each key the player types, a password in a browser included, and a reader that keeps, logs or passes them on is a keylogger, and is flagged as one when it hooks the keyboard | I | 2 | 4 | 8 | `[Voice]` | Only the chosen button's state kept, and no low-level hook (DATA-21) |

## The Driving Threats

Ranked by score, the highest first, and among equal scores the higher impact first, one list per phase. A threat ranked above its score says why. "Driving, 3rd" in a row means the third of `[Ledger]`'s list.

### `[Ledger]`

1. **T21 A detail about the developer is published** (20). The privacy scan (`docs/security/README.md` "The Privacy Scan") runs as git's pre-commit hook and before every push (DEV-2), over the files in the index, the identity git would record and the commits not yet pushed, with patterns kept outside the repo. Every commit is authored as the handle with GitHub's no-reply address (DEV-1). Every issue body and comment is written to a file and scanned before it is posted, with the scan's `-Path` (DEV-4). What remains: a detail no pattern names, and anything published before it was caught, since history is never rewritten; accepted as R2.
2. **T22 The build carries the developer's paths** (20). Every build maps its source and output paths to a root that names nothing of the PC (DEV-5), and the published executable passes the privacy scan before it is shared or published (DEV-6), so that a pattern the mapping misses is still caught. Stack traces in the app's log name methods, never files (DATA-6). What remains: a path that no pattern names, accepted with T21's as R2.
3. **T6 Easy Anti-Cheat or CIG acts against the account** (10), ranked above its score: a sanction can't be undone, and nothing touching the game's process is the project's premise (`CLAUDE.md` "Ground Rules"). The app opens the game's process for no more than the least access needed to find it and see it end (GAME-1), and never reads or writes its memory, loads anything into it, hooks it or installs a driver (GAME-2). It opens the game's files read-only and lets the game go on writing them (GAME-3), writes nothing into the game's folders but the missing telemetry lines, which it appends to the channel's `user.cfg` only on the player's command, never changing a line already there (GAME-4), reads none of the archive's entries that CIG encrypted (GAME-18), and talks to the telemetry service only on `127.0.0.1` (GAME-5), the service the game offers for this. From `[Voice]` it also sends key presses, each one command's one action, as T41's mitigation says. What remains: CIG or Easy Anti-Cheat deciding later that reading the telemetry or the log is itself objectionable, accepted as R6, or that the key presses are, accepted as R11.
4. **T16 The app's log holds values** (16). The log holds what happened and no values: no amount, balance, name, ID, address, location, frame or line, whole or in part (DATA-5). An exception that may carry input is logged by its type and the method that raised it, never its message (DATA-6). A test feeds made-up input carrying marker values through the parsers and the recorder and fails if a marker reaches the log (DATA-7). What remains: a log line added in a path no test feeds; accepted as R4.
5. **T23 The player's data reaches a Claude session or a commit** (16). No recording, ledger or copy of `Game.log` is kept in the working copy, ignored or not, and the tests use made-up data only (DEV-7), so that neither a commit nor a Claude session working in the repo comes upon one. From `[Voice]` that holds for a clip of a voice too, the developer's own clips for measuring speech-to-text included, since a published voice names its speaker (DEV-12). The project's Claude settings deny reading the app's data folder (DEV-8), and the ledger's design works from a recording's summary, never the recording (#14). What remains: a command that reaches the data some other way, or a file the developer pastes; accepted as R5.
6. **T15 The ledger leaves the PC through a sync or backup tool** (12). The app keeps its files in the player's local application data, never in the roaming profile, Documents, the Desktop or a folder OneDrive manages (DATA-1), since those are the folders Windows' own sync and backup copy by default. What remains: a backup of the whole disk, or of the local application data, that the player chose; accepted as R3.
7. **T17 The ledger keeps identifiers no feature uses** (12). The recorder keeps only the fields the ledger's design names, each for a feature that uses it (DATA-3), and never the player's handle, their account or character IDs, the server's or shard's address, or another player's name (DATA-4), so that a leak of the ledger by T15, T16 or T23 tells the most about play and the least about who played. What remains is the record of play itself, the ledger's purpose, and is what DATA-1 and DATA-2 keep on the PC.
8. **T25 A poisoned package or tool runs code** (10), a driving threat for its impact of 5. Its likelihood is 2, since every later phase may add packages, and a typo-squatted name or a package added in a hurry is the mistake the checks are there to catch. Two packages are referenced: `xunit.v3`, which runs only at a build or a test run, and `System.CommandLine` (ADR 0007), which NativeAOT compiles into the executable, so that its code runs wherever the app does. Every package comes from nuget.org alone, through package source mapping, at the version the lock files pin, and NuGet's audit fails the build on a high or critical advisory (DEV-9). A version changes only by a commit to `Directory.Packages.props`, and each new package is the developer's decision (the user-level `CLAUDE.md`). A tool a script downloads is pinned and checked against its SHA-256 before it runs (DEV-10), and from `[Voice]` so is a native library or a model file before the app first loads it (DEV-13). What remains: a release poisoned by its own publisher, which the pin keeps out only until the developer updates to it and the audit catches only once an advisory names it, and a tool installed by hand rather than by a script; accepted as R9.

### `[Voice]`

1. **T7 An action is sent without the player's command** (15), ranked first for its impact of 5: a sanction or a lost ship can't be undone, and acting only on the player's command is the project's premise (`CLAUDE.md` "Ground Rules"). An action is sent only in answer to a command the player spoke while holding push-to-talk, and one the LLM chose only once the code has found it among the actions the LLM was offered (GAME-11). The microphone is open only while the button is held (DATA-14), so that neither the game's sound nor another player on comms can speak a command. A destructive action waits for the player's confirmation, a fixed phrase recognised on the PC in a new push-to-talk utterance within a time-out, never the LLM's judgement (GAME-11). Text from the game never reaches an exchange that can send an action: once a location, a contract's title, a faction or a player's name has entered an exchange, through its prompt or a query's result, no action the LLM chooses in it is carried out (GAME-16). What remains: an action that is not destructive sent on a command that was misheard, or matched to the wrong phrase; accepted as R10.
2. **T41 One utterance plays a sequence of actions** (15), ranked with T7 for its impact of 5. Each command maps to exactly one game action, sent as that action's binding and never repeated without a new command (GAME-15). One utterance leads to at most three actions, however many the LLM chooses (GAME-17), and to at most four requests to the LLM (CLOUD-5), so that a steered or looping model can't play a sequence. What remains: CIG deciding that a key press sent on a spoken command is a macro, one to one or not; accepted as R11.
3. **T37 What the player said, or what they were answered, is kept** (16). Nothing of what the player said, of a request to a cloud service or of an answer is kept beyond its exchange: not in the ledger, the log or a file, and the log names what happened, never what was said (DATA-19). Values from the ledger in an answer are already kept from the log by DATA-5, and an exception by its type (DATA-6). A test feeds made-up utterances and answers carrying marker values through the speech, LLM and action paths and fails if a marker reaches the log (DATA-20). What remains: a log line added in a path no test feeds, accepted with T16's as R4, and a library that keeps what it is given, accepted as R14.
4. **T24 A secret is committed** (12). No key is ever in a file, the settings or the repo, since Windows keeps it (DATA-15), and the command that sets one reads it without echo, never from an argument, so that the shell's history never holds it (DATA-22). The secret scan runs before every push (DEV-3), and finds a key of each service the app calls, checked with a made-up key of its shape when the service is chosen (DEV-14). The tests call no service and hold no key: the LLM and the speech services are behind interfaces (#140, #143). What remains: a key pasted into an issue or a comment, which the secret scan does not read, or one of a shape no rule matches; accepted as R13.
5. **T27 An API key is taken** (12). Windows' Credential Manager keeps each key, persisted on this PC alone so that a roaming profile does not carry it, and the app reads it only when a request needs it (DATA-15). No key is in the shell's history (DATA-22) or an exception's message (DATA-6). It goes only to its service's host, over HTTPS, with no redirect followed (CLOUD-1), and the service's own spending limit, which the app tells the player to set, bounds what a taken key can spend (CLOUD-8). What remains: malware running as the player, which can read what Windows keeps for the player; accepted with T20 as R1.
6. **T26 A field beyond the allow-list is sent** (12). What goes to a cloud service is only the player's words, or their audio, for the utterance they spoke, and the fields an allow-list names in one place in the code, which never names the handle, an account or character ID, a server or a shard, or another player's name (DATA-13). A test builds every kind of request from made-up input carrying marker values in every field the list does not name, and fails if one is sent (DATA-17). The character's vitals, which are health data, leave only in the result of the question that asked for them (`player_status`, or `query` over the view `player_now`), rounded and banded, or as a band alone in the note of what is not well (DATA-23). A service that trains on what it is sent is not chosen, and the ADR that chooses each names what the service keeps and for how long (CLOUD-2). What remains: what the list sends, kept by the service under its terms; accepted as R12.
7. **T36 A recording of the player's voice is kept on disk** (12). The voice is held in memory only, never written to a file, a temporary one included, and released once its text is recognised (DATA-18). The developer's own clips stay outside the working copy (DEV-12). What remains: a speech library's own cache or log, or Windows' crash dump of the app while it holds audio; accepted as R14.

### `[Crew]`

1. **T46 Text in a table steers what is shown, said or done** (10), a driving threat for its impact of 5: an action steered by text that others wrote is T7's harm. Every name in UEX's tables is treated as text from the game (CLOUD-20). Its control, bidirectional and invisible characters are replaced before it is printed or spoken (GAME-13, CLOUD-11), and no action the LLM chose is carried out from an exchange it has entered (GAME-16), so that a name can steer at most the words of an answer. A name is at most 80 characters, or its row is dropped (CLOUD-19). What remains: a name that misleads what is said, which the player hears as a shop's or a place's name; accepted with the low threats as R17.

### Later Phases

The driving threats of later phases, written in full when their phase is planned:

- **T30** (15) `[FrontEnds]`: the plugin's channel driven by another process or a page. LOCAL-10.
- **T31** (10) `[Public]`: a tampered build handed to players. DEV-11.
- **T34** (10) `[Overlay]`: the overlay taken for a cheat's by Easy Anti-Cheat. GAME-14.

## Accepted Risks

What remains of a driving threat after its mitigation, and the low threats as they stand, accepted by the developer, each with its reason and what reopens it. A risk's "Revisit" coming true runs the threat model again over it; the risk is then accepted again, narrowed, or given a mitigation.

| ID | Risk | Why it is accepted | Revisit |
|---|---|---|---|
| R1 | Malware running as the player reads or changes all the app holds, the API keys Windows keeps for the player included, and can answer as the telemetry service (T1, T20, T27) | Code running as the player can do anything the player can; no control inside the app stops it, and the PC's own defences are the control. A key's spending limit at its service bounds what a taken key costs | The app holding something worth more than the player's own files, or the app published to other players |
| R2 | A detail about the developer published past the scan: one no pattern names, or one in an issue or comment before DEV-4 is met (T21, T22) | Prevention is the only control, since what is pushed is copied and history is never rewritten; the scan and its patterns are that control | A detail found published, the patterns file found missing, or a new place that publishes (a wiki, a release, a package) |
| R3 | A backup the player chose copies the ledger off the PC (T15) | A backup of the whole disk is the player's decision about their own data, and the app can't see it | The app published to other players |
| R4 | A log line that holds a value, or what the player said or was answered, added in a path no test feeds (T16, T37) | The tests cover the parsers and the recorder, and from `[Voice]` the speech, LLM and action paths, where values and words are; every other line is read in review | A value, a transcript or an answer found in a log |
| R5 | A Claude session reads the player's data despite the deny rule: through a shell command, or a file the developer pastes (T23) | The developer works with Claude in this repo; with nothing raw in the working copy and the deny rule in place, reading the data is a decision, not a default | A recording, the ledger or a `Game.log` line found in a session or a commit |
| R6 | CIG or Easy Anti-Cheat decides that reading the telemetry service or `Game.log` is objectionable (T6) | The service and the log are the game's own, and the app does nothing else to the game; the developer decided on #150 to go on for their own use, since the app does nothing the EULA names as its example (`docs/security/the-game.md` "CIG's Terms") | A notice from CIG or Easy Anti-Cheat, a change in CIG's terms, or publishing, before which CIG's support is asked in writing |
| R7 | The ledger lost with the disk (T18) | A copy off the PC would break DATA-1; a backup is the player's choice | A loss of the ledger, or the app published to other players |
| R8 | The low threats as they stand, with the mitigations their rows give: T2, T3, T4, T5, T12, T19 | Each scores below 12, and none has an impact above 3 | A phase's start, which scores them again |
| R9 | A package or tool poisoned past the checks: a release poisoned by its own publisher, taken in at an update before an advisory names it, or a tool installed by hand (T25) | The packages are few, each one and each update is a commit the developer decides, and nuget.org's audit is the check a project of this size can run | A package added, an advisory against one the app uses, or the app published to other players, whose PCs a poisoned package would then reach |
| R10 | An action that is not destructive sent on a command that was misheard, or matched to the wrong phrase (T7) | It is what any voice command can do; the player spoke a command and hears what was sent, an action that is not destructive can be undone by the next one, and every destructive action waits for a confirmation | An action sent that the player did not speak, or a destructive one sent unconfirmed |
| R11 | CIG decides that a key press sent on a spoken command is macro software, though each command is one action (T6, T41) | The developer decided on #149 to go on for their own use, with each command one action, the most plausible reading of a term CIG does not define; voice-command tools are in wide use with no action from CIG that is known (`docs/security/the-game.md` "CIG's Terms") | A notice from CIG or Easy Anti-Cheat, a change in CIG's terms, or publishing, before which CIG's support is asked in writing |
| R12 | What the allow-list sends, the player's words, their voice when speech-to-text runs in the cloud, and the fields named, is kept by the service under its terms, and reaches whoever breaches it (T26) | It is what a cloud service costs, and the player chooses it by setting its key; the list keeps what is sent to the play, not the player, and no service that trains on it is chosen (CLOUD-2) | A service's terms changed, a breach at one, or the app published to other players |
| R13 | A key published past the secret scan: pasted into an issue or a comment, which the scan does not read, or of a shape no rule matches (T24) | No file and no history holds a key, so publishing one takes a deliberate paste; a published key is revoked and replaced at its service, which ends its use | A key found published |
| R14 | A library keeps what the app gives it, a speech library's cache or log, or Windows writes a crash dump of the app while it holds audio or an answer (T36, T37) | The dump is Windows' own, kept on the PC and deleted with its report; each library is read for what it writes when it is chosen: `whisper.cpp` writes no file and prints nothing with the app's settings (ADR 0013), and sherpa-onnx writes no file when it speaks, but prints to standard error, and with its debug off names the text only for a word in none of its lexicons or text it can't convert, which the app's own lookup of each word prevents (ADR 0015) | A file holding audio, a transcript or an answer found where the app did not write it |
| R15 | The low threats of `[Voice]` as they stand, with the mitigations their rows give: T8, T28, T29, T35, T38, T39, T40 | Each scores below 12; the two of impact 4, T35 and T39, need a mistake that their requirement is there to catch | A phase's start, which scores them again |
| R16 | What UEX keeps of the daily download: the PC's IP address, the device information its terms name and, with the token, the player's UEX account, for the period UEX names in answer to #398 (T47) | The request carries nothing about play: whole tables, at fixed paths, on the app's own timer. The player chooses UEX by giving their token, and the download is not built until what UEX keeps, and for how long, is known (CLOUD-2, `docs/security/cloud-services.md` "UEX's Terms") | UEX's answer to #398's question, a change in its terms, or the app published to other players |
| R17 | The low threats of `[Crew]` as they stand, with the mitigations their rows give: T43, T44, T45, T47, T48, T49 and T50; and what remains of T46, a name that misleads what is said | Each scores below 12, and none has an impact above 3; T46's route to an action is closed by GAME-16 | A phase's start, which scores them again |

## Running It Again

The threat model is run again over what changed, so that a new threat finds its mitigation before the phase that exposes it closes:

- **An architecture change** that moves a trust boundary: its ADR names running the threat model again as a consequence.
- **A phase starting**: its milestone scores again the threats that begin in it, for what it actually builds.
- **Something new crossing a boundary**: a new public endpoint, an outside service, or a new kind of input.
- **An incident**, or an accepted risk's "Revisit" coming true.

Running it again means walking STRIDE over the boundaries that changed, scoring new threats with new numbers and changed ones again, and moving a threat in or out of the driving threats as its score says. A threat that no longer applies is deleted, and its number is not reused. What it finds that is not fixed at once is filed as an issue with the `area:security` label.
