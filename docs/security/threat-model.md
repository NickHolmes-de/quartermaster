# Threat Model

What the project must defend, against whom, and which threats drive the rest of `docs/security/`. It runs STRIDE (spoofing, tampering, repudiation, information disclosure, denial of service, elevation of privilege) across each trust boundary, scores each threat, and ranks them; those that score highest are the driving threats, each with its mitigation and what remains of it accepted as a risk.

Threats are `T` and accepted risks `R`, numbered so that other documents can cite them, and a number is never reused. This document holds no requirements of its own: a mitigation cites the requirements that carry it (`DATA-1`), in the documents `docs/security/README.md` "Documents" lists.

## Method

Each threat is scored by likelihood and impact, each from 1 to 5, and its score is their product. A threat is scored as it would stand in the last phase with none of the mitigations, so that the score says what the mitigation is for. The "From" column gives the phase the threat begins in, when its actor can first carry it out, which is the latest phase its mitigation's requirements may be tagged with.

| | Likelihood | Impact |
|---|---|---|
| 1 | Rare: needs someone who aims at this app or its player, with skill and a reason | Nuisance: a wrong reading or a restart, nothing lasting |
| 2 | Unlikely: needs a mistake that a check is there to catch, or an attack aimed at local tools of this kind | Minor: sessions unrecorded, or the report wrong until it is recomputed from the raw events |
| 3 | Possible: a mistake with no check against it, or a known attack on local endpoints; expected over the app's life | Serious: the ledger's history lost or wrong beyond recompute, or the player's data reaching one party it was not meant for |
| 4 | Likely: the natural way to build or work, unless something stops it; expected within a year of its phase | Severe: the player's data or a detail of the developer's PC published, or an API key taken |
| 5 | Expected: what happens by default, or what tools and people do routinely; expected within weeks | Critical: the game account sanctioned or lost, code run on the PC by someone else, or the developer named in public |

The driving threats are those scoring 12 or more, and every threat of impact 5 whose likelihood is 2 or more, since a critical outcome is not made acceptable by being unlikely. Under each boundary, a STRIDE letter with no line was considered and found nothing beyond the lines given. Repudiation has no line anywhere: the app has one user, who is also the only one who could deny an entry.

Threats that begin in `[Ledger]` are scored in full. Those of later phases are a line each, scored so that their rank is known, and are written in full when their phase is planned (`docs/security/README.md` "How a Requirement Is Written").

## Assets

Ranked, the first the most important.

1. **The developer's privacy**: the repo, its issues and its commits are public, and what is published there is copied and can't be taken back. A name, a path holding the user's name, the PC's name or a game account's name ties the developer to everything the repo holds.
2. **The game account's standing**: the player's account, with its ships and years of play. A sanction from Easy Anti-Cheat or under CIG's terms costs everything the account holds, and pointing at the code is no appeal.
3. **The PC the app runs on**: the app runs as the player, so a flaw that runs someone else's code in it, or in the developer's build, reaches every file the player has.
4. **The player's ledger and data at rest**: years of sessions, with balances, ships, fuel, contracts and their factions, and the zones travelled between, and on 5.0 locations. Its loss costs history that no recompute brings back; its disclosure says when, where and how the player plays.
5. **The API keys**, from `[Voice]`: each spends the player's money with a cloud service, and is worth taking for that.

## Actors

| Actor | Motive | Typical attacks | Threats | From |
|---|---|---|---|---|
| **The developer's own mistakes** | None: the developer is the only insider, and their likeliest harm is an accident | A path or a name pasted into an issue or a sample, a frame logged while debugging, a recording left in the working copy or read into a Claude session, a file opened without sharing, a package added in a hurry | T5, T8, T16, T17, T18, T21, T22, T23, T25, T32 | `[Ledger]` |
| **Readers of the public repo** | Anything they can use: who the developer is, a key to spend | Reading and scraping the repo, its history and its issues; bots that harvest committed secrets within minutes | T21, T22, T24 | `[Ledger]` |
| **The game, through its updates and its text** | None: it changes as it pleases, and carries text that other players chose | A patch that changes the telemetry or the log's lines; other players' names, and on 5.0 contract titles, in what the app reads | T2, T3, T4, T7, T12 | `[Ledger]` |
| **Easy Anti-Cheat and CIG's terms** | The game's integrity: they judge a tool by what it does to the game | Detecting handles to the game's process, injection and synthetic input; flagging windows drawn over the game; sanctions under the terms | T6, T7, T34 | `[Ledger]` |
| **Web pages in the player's browser** | The player's data, or a way into the app | DNS rebinding, cross-site requests, scanning the ports of `127.0.0.1` | T30 | `[FrontEnds]` |
| **Other local processes and users** | Whatever the app holds; most are not after it at all | Connecting to a local channel, reading files, answering as the telemetry service; malware running as the player | T1, T19, T20, T27, T30, T33 | `[Ledger]` |
| **Sync and backup tools** | None: they copy whatever lies in the folders they manage | OneDrive's backup of Documents and Desktop, a roaming profile, a cloud backup | T15 | `[Ledger]` |
| **The supply chain** | Reaching many machines through one dependency | A poisoned or typo-squatted package, a tampered download of a tool, a tampered build handed to players | T25, T31 | `[Ledger]` |
| **Cloud services** | Their own: they keep and use what they are sent | Retention, training on what is sent, a breach of their own, a bill | T26, T28, T29 | `[Voice]` |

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

The app finds the game by its running process. From `[Voice]` it sends actions to the game, as scan codes where telemetry takes none.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T6 | **Easy Anti-Cheat or CIG acts against the account** for something the app does to the game: a handle to its process with more than the least access, a read of its memory, anything loaded into it or hooked, a write into its folders | E | 2 | 5 | 10 | `[Ledger]` | Driving, 3rd |
| T7 | **An action is sent without the player's command**: a misheard phrase, the LLM's own choice, or text from the game (another player's name, a contract's title) that steers the LLM into a destructive action | E, T | 3 | 5 | 15 | `[Voice]` | Driving in `[Voice]`: only on a command, the LLM's choice checked against the game's actions, a destructive action confirmed by voice (GAME-11) |
| T8 | **Scan codes reach another window**, when the game is not in front | T | 3 | 2 | 6 | `[Voice]` | Sent only while the game's window has the focus (GAME-12) |

### B4: The Console Report and the Terminal

The report is printed in the console, and the player labels an entry the rules cannot place there (`docs/brief.md` "The Ledger"). The app opens no endpoint in `[Ledger]`. What it prints holds text from the game. The numbers T9 to T11, T13 and T14 are retired.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T12 | **Text from the game steers the terminal**: a location, a contract's title or a player's name carries escape sequences or bidirectional controls, which move the cursor, rewrite what the report shows, set the clipboard or reorder a figure | T | 2 | 2 | 4 | `[Ledger]` | Every control character replaced before it is printed (GAME-13) |

### B5: The App and Its Files

The app keeps the ledger, its log and its settings on the PC (`docs/brief.md` "Personal Data").

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T15 | **The ledger leaves the PC through a sync or backup tool**: kept in Documents, on the Desktop or in the roaming profile, it is copied to a cloud account | I | 4 | 3 | 12 | `[Ledger]` | Driving, 6th |
| T16 | **The app's log holds values**: a frame, a log line, a balance, a name or an exception's message with the input in it; and a log shared to ask for help, in an issue, publishes them | I | 4 | 4 | 16 | `[Ledger]` | Driving, 4th |
| T17 | **The ledger keeps identifiers no feature uses**: whole frames and lines, with the handle, the account IDs and the server addresses, so that every leak of it identifies the player | I | 4 | 3 | 12 | `[Ledger]` | Driving, 7th |
| T18 | **The ledger is corrupted or lost**: a crash or a power cut mid-write, a full disk, two instances writing at once | T, D | 3 | 3 | 9 | `[Ledger]` | Flushed before it counts (DATA-8); a torn record set aside, never fatal (DATA-9); never rewritten (DATA-10); one writer (DATA-11); the disk itself, accepted (R7) |
| T19 | **Another Windows user on the PC reads the app's files** | I | 1 | 3 | 3 | `[Ledger]` | The player's own local folder (DATA-1), its access never widened (DATA-2) |
| T20 | **Malware running as the player** reads or changes everything the app holds, and later the keys Windows keeps for the player | S, T, I, E | 2 | 4 | 8 | `[Ledger]` | None the app can give: accepted (R1) |

### B6: The Developer's Working Copy and the Outside World

The repo, its commits and its issues are public on GitHub. A Claude session is an outside service too: what it reads leaves the PC.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T21 | **A detail about the developer is published**: a name, a path holding the user's name, the PC's name or a game account's name, in a file, a commit, an issue or a comment | I | 4 | 5 | 20 | `[Ledger]` | Driving, 1st |
| T22 | **The build carries the developer's paths**: the executable's debug directory and its symbols name the source and output paths, which hold the user's name, and a stack trace or the executable shared publishes them | I | 5 | 4 | 20 | `[Ledger]` | Driving, 2nd |
| T23 | **The player's data reaches a Claude session or a commit**: a recording, the ledger or a copy of `Game.log` kept in the working copy, or used as a test's sample | I | 4 | 4 | 16 | `[Ledger]` | Driving, 5th |
| T24 | **A secret is committed**: an API key in a settings file, a sample or a script | I | 3 | 4 | 12 | `[Voice]` | Driving in `[Voice]`: the secret scan before every push (DEV-3), already in place; the keys kept by Windows (DATA-15) |
| T25 | **A poisoned package or tool runs code**: on the developer's PC at a restore, a build, a test run or a scan, and, for a package compiled into the executable, on the player's PC whenever the app runs | T, E | 2 | 5 | 10 | `[Ledger]` | Driving, 8th |

### B7: The App and Cloud Services

From `[Voice]`: speech-to-text, the LLM and text-to-speech, each called with a key the player holds.

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T26 | **A field beyond the allow-list is sent** to a cloud service: the handle, an account ID, a server | I | 4 | 3 | 12 | `[Voice]` | Driving in `[Voice]`: only allow-listed fields leave the PC (DATA-13) |
| T27 | **An API key is taken**, from a file, the log or a backup | I | 3 | 4 | 12 | `[Voice]` | Driving in `[Voice]`: kept by Windows (DATA-15) |
| T28 | **The player's voice is sent beyond push-to-talk** | I | 2 | 3 | 6 | `[Voice]` | Audio only while the button is held (DATA-14) |
| T29 | **A cloud service fails or bills without bound**: calls that loop or retry | D | 2 | 2 | 4 | `[Voice]` | Everything works without the LLM (`docs/brief.md` "The LLM's Place"); bounds on calls, written when Phase 2 is planned |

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

## The Driving Threats

Ranked by score, the highest first, and among equal scores the higher impact first. A threat ranked above its score says why.

1. **T21 A detail about the developer is published** (20). The privacy scan (`docs/security/README.md` "The Privacy Scan") runs as git's pre-commit hook and before every push (DEV-2), over the files in the index, the identity git would record and the commits not yet pushed, with patterns kept outside the repo. Every commit is authored as the handle with GitHub's no-reply address (DEV-1). Every issue body and comment is written to a file and scanned before it is posted, with the scan's `-Path` (DEV-4). What remains: a detail no pattern names, and anything published before it was caught, since history is never rewritten; accepted as R2.
2. **T22 The build carries the developer's paths** (20). Every build maps its source and output paths to a root that names nothing of the PC (DEV-5), and the published executable passes the privacy scan before it is shared or published (DEV-6), so that a pattern the mapping misses is still caught. Stack traces in the app's log name methods, never files (DATA-6). What remains: a path that no pattern names, accepted with T21's as R2.
3. **T6 Easy Anti-Cheat or CIG acts against the account** (10), ranked above its score: a sanction can't be undone, and nothing touching the game's process is the project's premise (`CLAUDE.md` "Ground Rules"). The app opens the game's process for no more than the least access needed to find it and see it end (GAME-1), and never reads or writes its memory, loads anything into it, hooks it or installs a driver (GAME-2). It opens the game's files read-only and lets the game go on writing them (GAME-3), writes nothing into the game's folders but the missing telemetry lines, which it appends to the channel's `user.cfg` only on the player's command, never changing a line already there (GAME-4), and talks to the telemetry service only on `127.0.0.1` (GAME-5), the service the game offers for this. What remains: CIG or Easy Anti-Cheat deciding later that reading the telemetry or the log is itself objectionable; accepted as R6.
4. **T16 The app's log holds values** (16). The log holds what happened and no values: no amount, balance, name, ID, address, location, frame or line, whole or in part (DATA-5). An exception that may carry input is logged by its type and the method that raised it, never its message (DATA-6). A test feeds made-up input carrying marker values through the parsers and the recorder and fails if a marker reaches the log (DATA-7). What remains: a log line added in a path no test feeds; accepted as R4.
5. **T23 The player's data reaches a Claude session or a commit** (16). No recording, ledger or copy of `Game.log` is kept in the working copy, ignored or not, and the tests use made-up data only (DEV-7), so that neither a commit nor a Claude session working in the repo comes upon one. The project's Claude settings deny reading the app's data folder (DEV-8), and the ledger's design works from a recording's summary, never the recording (#14). What remains: a command that reaches the data some other way, or a file the developer pastes; accepted as R5.
6. **T15 The ledger leaves the PC through a sync or backup tool** (12). The app keeps its files in the player's local application data, never in the roaming profile, Documents, the Desktop or a folder OneDrive manages (DATA-1), since those are the folders Windows' own sync and backup copy by default. What remains: a backup of the whole disk, or of the local application data, that the player chose; accepted as R3.
7. **T17 The ledger keeps identifiers no feature uses** (12). The recorder keeps only the fields the ledger's design names, each for a feature that uses it (DATA-3), and never the player's handle, their account or character IDs, the server's or shard's address, or another player's name (DATA-4), so that a leak of the ledger by T15, T16 or T23 tells the most about play and the least about who played. What remains is the record of play itself, the ledger's purpose, and is what DATA-1 and DATA-2 keep on the PC.
8. **T25 A poisoned package or tool runs code** (10), a driving threat for its impact of 5. Its likelihood is 2, since every later phase may add packages, and a typo-squatted name or a package added in a hurry is the mistake the checks are there to catch. Two packages are referenced: `xunit.v3`, which runs only at a build or a test run, and `System.CommandLine` (ADR 0007), which NativeAOT compiles into the executable, so that its code runs wherever the app does. Every package comes from nuget.org alone, through package source mapping, at the version the lock files pin, and NuGet's audit fails the build on a high or critical advisory (DEV-9). A version changes only by a commit to `Directory.Packages.props`, and each new package is the developer's decision (the user-level `CLAUDE.md`). A tool a script downloads is pinned and checked against its SHA-256 before it runs (DEV-10). What remains: a release poisoned by its own publisher, which the pin keeps out only until the developer updates to it and the audit catches only once an advisory names it, and a tool installed by hand rather than by a script; accepted as R9.

The driving threats of later phases, written in full when their phase is planned:

- **T7** (15) `[Voice]`: an action without the player's command. GAME-11.
- **T30** (15) `[FrontEnds]`: the plugin's channel driven by another process or a page. LOCAL-10.
- **T24** (12) `[Voice]`: a secret committed. DEV-3, DATA-15.
- **T26** (12) `[Voice]`: a field beyond the allow-list sent out. DATA-13.
- **T27** (12) `[Voice]`: an API key taken. DATA-15.
- **T31** (10) `[Public]`: a tampered build handed to players. DEV-11.
- **T34** (10) `[Overlay]`: the overlay taken for a cheat's by Easy Anti-Cheat. GAME-14.

## Accepted Risks

What remains of a driving threat after its mitigation, and the low threats as they stand, accepted by the developer, each with its reason and what reopens it. A risk's "Revisit" coming true runs the threat model again over it; the risk is then accepted again, narrowed, or given a mitigation.

| ID | Risk | Why it is accepted | Revisit |
|---|---|---|---|
| R1 | Malware running as the player reads or changes all the app holds, and can answer as the telemetry service (T1, T20) | Code running as the player can do anything the player can; no control inside the app stops it, and the PC's own defences are the control | The app holding something worth more than the player's own files, or the app published to other players |
| R2 | A detail about the developer published past the scan: one no pattern names, or one in an issue or comment before DEV-4 is met (T21, T22) | Prevention is the only control, since what is pushed is copied and history is never rewritten; the scan and its patterns are that control | A detail found published, the patterns file found missing, or a new place that publishes (a wiki, a release, a package) |
| R3 | A backup the player chose copies the ledger off the PC (T15) | A backup of the whole disk is the player's decision about their own data, and the app can't see it | The app published to other players |
| R4 | A log line that holds a value, added in a path no test feeds (T16) | The test covers the parsers and the recorder, where values are; every other line is read in review | A value found in a log |
| R5 | A Claude session reads the player's data despite the deny rule: through a shell command, or a file the developer pastes (T23) | The developer works with Claude in this repo; with nothing raw in the working copy and the deny rule in place, reading the data is a decision, not a default | A recording, the ledger or a `Game.log` line found in a session or a commit |
| R6 | CIG or Easy Anti-Cheat decides that reading the telemetry service or `Game.log` is objectionable (T6) | The service and the log are the game's own, and the app does nothing else to the game; the decision is CIG's, and out of the app's reach | A notice from CIG or Easy Anti-Cheat, a change in CIG's terms, or Phase 2's start, which reads the terms before sending actions (`docs/brief.md` "Open Points") |
| R7 | The ledger lost with the disk (T18) | A copy off the PC would break DATA-1; a backup is the player's choice | A loss of the ledger, or the app published to other players |
| R8 | The low threats as they stand, with the mitigations their rows give: T2, T3, T4, T5, T12, T19 | Each scores below 12, and none has an impact above 3 | A phase's start, which scores them again |
| R9 | A package or tool poisoned past the checks: a release poisoned by its own publisher, taken in at an update before an advisory names it, or a tool installed by hand (T25) | The packages are few, each one and each update is a commit the developer decides, and nuget.org's audit is the check a project of this size can run | A package added, an advisory against one the app uses, or the app published to other players, whose PCs a poisoned package would then reach |

## Running It Again

The threat model is run again over what changed, so that a new threat finds its mitigation before the phase that exposes it closes:

- **An architecture change** that moves a trust boundary: its ADR names running the threat model again as a consequence.
- **A phase starting**: its milestone scores again the threats that begin in it, for what it actually builds.
- **Something new crossing a boundary**: a new public endpoint, an outside service, or a new kind of input.
- **An incident**, or an accepted risk's "Revisit" coming true.

Running it again means walking STRIDE over the boundaries that changed, scoring new threats with new numbers and changed ones again, and moving a threat in or out of the driving threats as its score says. A threat that no longer applies is deleted, and its number is not reused. What it finds that is not fixed at once is filed as an issue with the `area:security` label.
