# Threat Model

What the project must defend, against whom, and which threats drive the rest of `docs/security/`. It runs STRIDE (spoofing, tampering, repudiation, information disclosure, denial of service, elevation of privilege) across each trust boundary, scores each threat, and ranks them; those that score highest are the driving threats, each with its mitigation and what remains of it accepted as a risk.

Threats are `T` (`docs/security/threats-by-boundary.md`) and accepted risks `R`, numbered so that other documents can cite them, and a number is never reused. This document holds no requirements of its own: a mitigation cites the requirements that carry it (`DATA-1`), in the documents `docs/security/README.md` "Documents" lists.

Two of its parts are documents of their own, so that a task reads only what it needs: the threats across each trust boundary, with their scores, in `docs/security/threats-by-boundary.md`; and the driving threats, ranked for each phase with their mitigations, in `docs/security/driving-threats.md`.

## Method

Each threat is scored by likelihood and impact, each from 1 to 5, and its score is their product. A threat is scored as it would stand in the last phase with none of the mitigations, so that the score says what the mitigation is for. The "From" column gives the phase the threat begins in, when its actor can first carry it out, which is the latest phase its mitigation's requirements may be tagged with.

| | Likelihood | Impact |
|---|---|---|
| 1 | Rare: needs someone who aims at this app or its player, with skill and a reason | Nuisance: a wrong reading or a restart, nothing lasting |
| 2 | Unlikely: needs a mistake that a check is there to catch, or an attack aimed at local tools of this kind | Minor: sessions unrecorded, or the report wrong until it is recomputed from the raw events |
| 3 | Possible: a mistake with no check against it, or a known attack on local endpoints; expected over the app's life | Serious: the ledger's history lost or wrong beyond recompute, the player's data reaching one party it was not meant for, or a bill well beyond what the player expected |
| 4 | Likely: the natural way to build or work, unless something stops it; expected within a year of its phase | Severe: the player's data or a detail of the developer's PC published, or an API key taken |
| 5 | Expected: what happens by default, or what tools and people do routinely; expected within weeks | Critical: the game account sanctioned or lost, code run on the PC by someone else, or the developer named in public |

The driving threats are those scoring 12 or more, and every threat of impact 5 whose likelihood is 2 or more, since a critical outcome is not made acceptable by being unlikely. Under each boundary (`docs/security/threats-by-boundary.md`), a STRIDE letter with no line was considered and found nothing beyond the lines given. Repudiation has no line anywhere: the app has one user, who is also the only one who could deny an entry.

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
| **The LLM** | None: it writes what is likely, not what is true, and follows text it is given | A number it made up, rounded or misread, a tool it was not offered, many tool calls where one was asked for, an answer or a choice steered by text from the game | T7, T29, T38, T41 | `[Voice]` |
| **Web pages in the player's browser** | The player's data, or a way into the app | DNS rebinding, cross-site requests, scanning the ports of `127.0.0.1` | T30 | `[FrontEnds]` |
| **Other local processes and users** | Whatever the app holds; most are not after it at all | Connecting to a local channel, reading files, answering as the telemetry service; malware running as the player | T1, T19, T20, T27, T30, T33 | `[Ledger]` |
| **Sync and backup tools** | None: they copy whatever lies in the folders they manage | OneDrive's backup of Documents and Desktop, a roaming profile, a cloud backup | T15 | `[Ledger]` |
| **The supply chain** | Reaching many machines through one dependency | A poisoned or typo-squatted package, a tampered download of a tool, a tampered build handed to players | T25, T31 | `[Ledger]` |
| **Cloud services** | Their own: they keep and use what they are sent | Retention, training on what is sent, a breach of their own, a bill, a response the app did not expect; from `[Crew]`, UEX's tables, with names its contributors wrote and prices players reported, and an API that changes | T26, T28, T29, T40, T45, T46, T47, T48, T49 | `[Voice]` |

## The Threats, by Boundary

The threats across each trust boundary, scored, are in `docs/security/threats-by-boundary.md`.

## The Driving Threats

The driving threats, ranked for each phase with their mitigations, are in `docs/security/driving-threats.md`.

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
| R8 | The low threats as they stand, with the mitigations their rows give (`docs/security/threats-by-boundary.md`): T2, T3, T4, T5, T12, T19 | Each scores below 12, and none has an impact above 3 | A phase's start, which scores them again |
| R9 | A package or tool poisoned past the checks: a release poisoned by its own publisher, taken in at an update before an advisory names it, or a tool installed by hand (T25) | The packages are few, each one and each update is a commit the developer decides, and nuget.org's audit is the check a project of this size can run | A package added, an advisory against one the app uses, or the app published to other players, whose PCs a poisoned package would then reach |
| R10 | An action that is not destructive sent on a command that was misheard, or matched to the wrong phrase (T7) | It is what any voice command can do; the player spoke a command and hears what was sent, an action that is not destructive can be undone by the next one, and every destructive action waits for a confirmation | An action sent that the player did not speak, or a destructive one sent unconfirmed |
| R11 | CIG decides that a key press sent on a spoken command is macro software, though each command is one action (T6, T41) | The developer decided on #149 to go on for their own use, with each command one action, the most plausible reading of a term CIG does not define; voice-command tools are in wide use with no action from CIG that is known (`docs/security/the-game.md` "CIG's Terms") | A notice from CIG or Easy Anti-Cheat, a change in CIG's terms, or publishing, before which CIG's support is asked in writing |
| R12 | What the allow-list sends, the player's words, their voice when speech-to-text runs in the cloud, and the fields named, is kept by the service under its terms, and reaches whoever breaches it (T26) | It is what a cloud service costs, and the player chooses it by setting its key; the list keeps what is sent to the play, not the player, and no service that trains on it is chosen (CLOUD-2) | A service's terms changed, a breach at one, or the app published to other players |
| R13 | A key published past the secret scan: pasted into an issue or a comment, which the scan does not read, or of a shape no rule matches (T24) | No file and no history holds a key, so publishing one takes a deliberate paste; a published key is revoked and replaced at its service, which ends its use | A key found published |
| R14 | A library keeps what the app gives it, a speech library's cache or log, or Windows writes a crash dump of the app while it holds audio or an answer (T36, T37) | The dump is Windows' own, kept on the PC and deleted with its report; each library is read for what it writes when it is chosen: `whisper.cpp` writes no file and prints nothing with the app's settings (ADR 0013), and sherpa-onnx writes no file when it speaks, but prints to standard error, and with its debug off names the text only for a word in none of its lexicons or text it can't convert, which the app's own lookup of each word prevents (ADR 0015) | A file holding audio, a transcript or an answer found where the app did not write it |
| R15 | The low threats of `[Voice]` as they stand, with the mitigations their rows give: T8, T28, T29, T35, T38, T39, T40; and what remains of T38 with no check of the answer's figures in the app (ADR 0038), a figure the model works out or misreads, spoken as it wrote it | Each scores below 12; the two of impact 4, T35 and T39, need a mistake that their requirement is there to catch; a wrong figure in T38 costs a trip or a choice in play, and the code gives every figure, with a word where its sign matters | A phase's start, which scores them again; or a rise in the sentences `measure-llm` reports with a figure no result held |
| R16 | What UEX keeps of the daily download: the PC's IP address, the device information its terms name and, with the token, the player's UEX account, for the period UEX names in answer to #398 (T47) | The request carries nothing about play: whole tables, at fixed paths, on the app's own timer. The player chooses UEX by giving their token, and the download is not built until what UEX keeps, and for how long, is known (CLOUD-2, `docs/security/cloud-services.md` "UEX's Terms") | UEX's answer to #398's question, a change in its terms, or the app published to other players |
| R17 | The low threats of `[Crew]` as they stand, with the mitigations their rows give: T43, T44, T45, T47, T48, T49 and T50, with T50's figure of a query's own left to the prompt and `measure-llm` (ADR 0038); and what remains of T46, a name that misleads what is said | Each scores below 12, and none has an impact above 3; T46's route to an action is closed by GAME-16 | A phase's start, which scores them again |
| R18 | Easy Anti-Cheat takes the overlay for a cheat's, or CIG decides a window over the game is objectionable, though it touches nothing of the game (T34) | The overlay is a window of its own process that draws nothing into the game, lets every click through and never takes the focus (GAME-14), and the app holds no handle to the game beyond GAME-1's; nothing CIG or Easy Anti-Cheat has published objects to such a window, and the developer decided on #32 to go on for their own use (`docs/security/the-game.md` "A Window Over the Game"). The report window works on its own, so the overlay can be turned off at once | A notice from CIG or Easy Anti-Cheat, a kick or a sanction while the overlay runs, a change in CIG's terms, or publishing, before which CIG's support is asked in writing |

## Running It Again

The threat model is run again over what changed, so that a new threat finds its mitigation before the phase that exposes it closes:

- **An architecture change** that moves a trust boundary: its ADR names running the threat model again as a consequence.
- **A phase starting**: its milestone scores again the threats that begin in it, for what it actually builds.
- **Something new crossing a boundary**: a new public endpoint, an outside service, or a new kind of input.
- **An incident**, or an accepted risk's "Revisit" coming true.

Running it again means walking STRIDE over the boundaries that changed, scoring new threats with new numbers and changed ones again, and moving a threat in or out of the driving threats as its score says. A threat that no longer applies is deleted, and its number is not reused. What it finds that is not fixed at once is filed as an issue with the `area:security` label.
