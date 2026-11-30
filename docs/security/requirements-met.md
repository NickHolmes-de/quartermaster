# Requirements Met

How each requirement is met: the test, the check, the build's rule, the configuration or the document that shows it, one table per phase. A phase's closing task writes its table, so that a phase closes only with every requirement tagged for it met. A requirement of a later phase met early is recorded in that phase's table, marked with the milestone that met it, and the phase's own close confirms it. The requirements themselves are in their documents, by identifier (`docs/security/README.md` "How a Requirement Is Written"); a test is named by its class.

## `[Ledger]` Phase 1: The Ledger

Every requirement the search for the tag finds has a row. A row that says "Not met" names the issue that tracks it, so that the phase closes only when each of those is closed or the developer has changed its requirement.

The threat model was walked against what was built. Each driving threat tagged `[Ledger]` has the mitigation it names in place, except where a row below says otherwise. No accepted risk's "Revisit" condition has come true.

| Requirement | How it is met |
|---|---|
| DEV-1 | This clone's local git config sets the handle and the no-reply address (`CLAUDE.md` "Working Conventions"). The setting holds it, and no check does |
| DEV-2 | For a commit: `-InstallHook` made `scripts/check-privacy.ps1` the pre-commit hook. For a push it is a step of the developer's routine (`CLAUDE.md` "Build and Test"), and no pre-push hook enforces it |
| DEV-3 | `scripts/check-secrets.ps1` is a step of the developer's routine before a push (`CLAUDE.md` "Build and Test"). No pre-push hook enforces it |
| DEV-4 | `scripts/check-privacy.ps1 -Path` scans a body or comment file, and `CLAUDE.md` "Build and Test" makes it a step before every post. The routine holds it, and no hook does |
| DEV-5 | `Directory.Build.props` sets `PathMap`, so that the compiler writes every path under the repo's root, the build output included, as `/_/` |
| DEV-6 | `scripts/publish.ps1` runs `check-privacy.ps1 -Path` over the executable, which it reads as UTF-8, single-byte and UTF-16 text, and fails the publish on a finding or when the scan can't run |
| DEV-7 | `git ls-files` lists no recording, ledger or `Game.log`, and the tests build their data in code (`Frames`, `Descriptors`, `RecorderTests`). `.gitignore` keeps out the build output and `.local/` |
| DEV-8 | `.claude/settings.json` denies `Read` of the app's folder under the local application data |
| DEV-9 | `nuget.config` clears every source but nuget.org and maps all packages to it. `Directory.Build.props` turns on lock files (`packages.lock.json` in both projects) and `NuGetAudit` for all packages at `high`, and warnings are errors, so that an advisory fails the build |
| DEV-10 | `scripts/check-secrets.ps1` pins gitleaks at 8.30.1 and compares the download's SHA-256 before it runs it |
| DATA-1 | `AppFolder.Path`, built from `Environment.SpecialFolder.LocalApplicationData`, is the one root of the app's files: the ledger, the log, the settings and the definitions cache |
| DATA-2 | No code sets an access rule: no `DirectorySecurity` or `FileSecurity` is used, so what Windows gives a new folder under the local application data holds. Read in the code, with no test |
| DATA-3 | `LedgerFileTests.Line_WritesTheFieldsInOrderAndLeavesUnknownOnesOut` and `Line_AContext_WritesOnlyWhatIsKnown` show that a record holds only the fields `docs/ledger.md` names |
| DATA-4 | `LedgerInputTests.LinesWithMarkerValues_ThroughTheParserAndTheAdapter_LeaveNoMarkerInTheAppsLog` feeds a handle, an ID, an address, a shard and a vehicle ID, and asserts that none is in a written record |
| DATA-5 | DATA-7's tests, for `Game.log` lines and telemetry frames, and a test in `GameLogSourceTests`. An exception's message is never logged (DATA-6) |
| DATA-6 | `AppLog.Describe` gives an exception's type and the method that raised it, and is the only way the log writes one (`AppLogTests.Error_AnExceptionWithInput_IsWrittenByItsTypeAndMethodOnly`, `Describe_AnInnerException_NamesItsTypeToo`). `TelemetryConnectionTests` checks that the server's status text stays out of the log |
| DATA-7 | `LedgerInputTests.LinesWithMarkerValues_ThroughTheParserAndTheAdapter_LeaveNoMarkerInTheAppsLog` feeds `Game.log` lines through the parser, the log's adapter and the recorder. `LedgerInputTests.FramesWithMarkerValues_ThroughTheFeedAndTheAdapters_LeaveNoMarkerInTheAppsLog` feeds frames through the feed, the layer's readings, their adapters and the recorder, wired as the background app wires them. Both check that the markers reached the ledger and none reached the log |
| DATA-8 | `LedgerFile.AppendAsync` writes with `Flush(flushToDisk: true)` before it returns |
| DATA-9 | `LedgerFileTests.ReadAsync_ATornLastRecord_IsSetAsideAndTheRestKept`, `AppendAsync_AfterATornRecord_StartsOnALineOfItsOwn` and `Parse_UnknownKindsFormatsAndGarbage_AreSetAsideAndCounted` |
| DATA-10 | `LedgerFile` only appends: it has no method that rewrites or removes a record |
| DATA-11 | `SingleInstance` holds a named mutex, and `LedgerFile.AppendAsync` opens the file with `FileShare.None` (`LedgerFileTests.ReadAsync_AFileAnotherProcessHolds_WaitsForItThenReads`, `AppendAsync_AFileThatStaysBusy_GivesUpAfterFiveSeconds`) |
| DATA-12 | `Recorder` sets `Game` on each record it writes, and `RecorderTests.TheGameStartsAfterTheApp_WritesGameStartWithTheChannelVersionAndBuild` checks the version |
| GAME-1 | `WindowsGameProcess` opens the process with `PROCESS_QUERY_LIMITED_INFORMATION` alone. Read in the code, with no test |
| GAME-2 | The only call on the game's process is that `OpenProcess`; no code reads memory, injects, hooks or installs a driver. Read in the code, with no test |
| GAME-3 | `GameLogReader` opens `Game.log` read-only, sharing read, write and delete (`GameLogReaderTests.Read_AFileOpenInTheGame_IsReadWhileItIsWritten`), and `TelemetryDefinitions` opens the executable the same way |
| GAME-4 | `TelemetrySetup.AddTo` is the app's only write into the game's folders. It opens `user.cfg` only to append (`FileMode.Append`) and keeps every byte already there (`TelemetrySetupTests.AddTo_AUserConfigWithOtherLinesAndComments_KeepsEveryByteAndAddsOnlyWhatIsMissing`, `AddTo_NothingMissing_ChangesNothing`). It runs only from `TelemetrySetup.Add`, which the player's command calls and nothing else does |
| GAME-5 | `GrpcClient` builds its address from `127.0.0.1`, and `TelemetryRun` starts the stream only while the game runs (`TelemetryRunTests.ASubscriberWhileTheGameDoesNotRun_StartsNothing`, `TheGameStopping_StopsTheStreamAtOnce`) |
| GAME-6 | `GrpcFraming.MaxMessageLength` is 4 MiB, and `GrpcFramingTests` checks that a longer message is refused |
| GAME-7 | `TelemetryConnection.StreamAsync` ends only its stream at any fault, and the wait doubles with each fault in a row up to 2 minutes (`TelemetryConnectionTests.Start_FaultyStreamsInARow_WaitLongerEachTimeUntilOneEndsCleanly`, `Start_AFaultTakingAFrame_EndsOnlyThatStream`, `FaultDelay_DoublesForEachFaultUpToTwoMinutes`) |
| GAME-8 | `GameLogReaderTests.Read_ALineLongerThanTheBound_IsDropped` and `Read_ALineThatIsNotValidUtf8_IsDropped` |
| GAME-9 | `GameLogReaderTests.Read_ALogStartedAfresh_IsReadFromItsStart` and `Read_ALogReplacedByALongerOne_IsReadFromItsStart` |
| GAME-10 | `GameLogSource` counts the lines of no known kind, without a time or dropped, and `TelemetryFeed` counts the fields that the frame's walk (`FrameTree`) finds, which `UnrecognisedFields.Count` gives for a message alone. Both log the counts as numbers only (`GameLogSourceTests.Stop_LogsHowManyLinesWereOfNoKnownKindAsCountsOnly`, `GameLogReaderTests.Dropped_CountsEachDroppedLineUntilTheReset`, `TelemetryFeedTests.Ended_LogsTheFramesAndTheFieldsNotRecognisedAsCountsOnly`, `UnrecognisedFieldsTests.Count_AFieldTheSchemaLacksAndAWrongWireType_AreCountedAtAnyDepth`) |
| GAME-13 | `ConsoleText.Clean` replaces every character of the ranges GAME-13 lists, which `UnsafeCharacters` in `Quartermaster.Core` holds, and keeps their neighbours (`ConsoleTextTests`, which also check that neither source holds an invisible character), and `ReportWriter` and `LabelCommand` pass the game's text through it. The voice takes the same characters out of what it speaks (`SpokenText`, `SpokenTextTests`) |
