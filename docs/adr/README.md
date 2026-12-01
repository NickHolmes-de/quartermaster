# Decisions

ADRs are append-only. A changed decision gets a new ADR that supersedes the old one; the old one's status says which ADR replaced it, and its content is never rewritten.

| ADR | Decision | Status |
|---|---|---|
| [0001](0001-use-csharp-and-dotnet.md) | Write the project in C# on .NET, built with one pinned SDK. | Accepted |
| [0002](0002-plan-work-in-github-milestones-and-issues.md) | Plan work as GitHub milestones and issues, sized for one session each. | Accepted |
| [0003](0003-build-on-the-games-local-telemetry-first.md) | Build on the game's local telemetry first, with `Game.log` and assumed state for what it lacks, through one game-state layer. | Accepted; "One game-state layer" superseded by 0010 |
| [0004](0004-speak-grpc-without-a-package.md) | Speak gRPC with .NET's own `HttpClient` and a small protobuf reader, with the schema read from the game's executable. | Accepted |
| [0005](0005-find-the-game-from-its-running-process.md) | Watch for the game's process and find its folder and channel from its path. | Accepted |
| [0006](0006-extract-the-default-bindings-from-the-game-archive.md) | Extract the default bindings from the game's archive with a tool in the repo, for sending actions as scan codes. | Accepted |
| [0007](0007-handle-the-command-line-with-system-commandline.md) | Define the commands, options and arguments with `System.CommandLine`, kept NativeAOT-clean. | Accepted |
| [0008](0008-read-the-report-in-the-console-until-the-overlay.md) | Read the report in the console in Phase 1, and from Phase 3 in a window of the app's own beside an overlay, in a process of its own. | Accepted |
| [0009](0009-keep-the-ledger-as-an-append-only-file-of-json-lines.md) | Keep the ledger as one append-only file of JSON lines, written with source-generated `System.Text.Json` and loaded whole. | Accepted |
| [0010](0010-feed-the-recorder-through-a-ledger-owned-input.md) | Feed the recorder through a union of game events that `Ledger` defines, translated from each source by adapters in `App`. | Accepted |
| [0011](0011-split-the-code-into-assemblies-by-layer.md) | Split the code into projects by layer (`Core`, telemetry, `Game.log`, the ledger and the executable), each depending only on those below it, linked into the one executable. | Accepted |
| [0012](0012-call-the-messages-api-with-httpclient-without-the-sdk.md) | Call Anthropic's Messages API with .NET's own `HttpClient` and source-generated `System.Text.Json`, without the Anthropic SDK, which fails under NativeAOT. | Accepted |
| [0013](0013-recognise-speech-locally-with-whisper-cpp-on-the-cpu.md) | Recognise speech on the PC through `whisper.cpp` on the CPU, with the `base.en` model, a prompt of the game's words and a 15-second context, in the background app's process, and match the fixed phrases on its text in code. | Accepted |
| [0014](0014-speak-dynamic-text-through-azure-neural-text-to-speech.md) | Speak dynamic text through a neural voice of Azure AI Speech, one streamed request for each answer from an EU region, make the fixed clips once with the same voice, and use no local model. | Superseded by 0015 |
| [0015](0015-speak-locally-with-kokoro-through-sherpa-onnx.md) | Speak dynamic text on the PC with Kokoro v1.0's `bf_isabella` voice through sherpa-onnx's C API, loaded around each answer, with a lexicon of the game's words and the fixed clips made by the same voice; supersedes 0014 in full. | Accepted; "Loaded only when it can be needed" superseded by 0017 |
| [0016](0016-fetch-the-voices-model-files-on-the-players-consent.md) | Fetch the voice's missing model files from their upstream hosts with `quartermaster setup`, only once the player has confirmed what will be downloaded, keeping each only when it matches its pinned SHA-256; redirects allowed for these keyless downloads alone. | Accepted |
| [0017](0017-keep-the-speaking-voice-loaded-while-voice-is-on.md) | Load the speaking voice as voice is switched on and free it only when voice is switched off, since freeing it gives back none of its memory and each reload adds more; supersedes 0015's "Loaded only when it can be needed". | Accepted |
| [0018](0018-build-each-players-store-of-places-from-their-own-archive.md) | Each player builds a store of places from their own `Data.p4k` with `quartermaster places update` once per patch; the app answers only from it, nothing extracted is committed or shipped, and the extractor (`Quartermaster.GameData`) and the store (`Quartermaster.Places`) are projects of their own. | Accepted |
| [0019](0019-set-the-app-up-in-a-separate-winui-app-that-writes-the-settings.md) | Set the app up in a separate WinUI 3 app, unpackaged and NativeAOT, which writes the settings file the background app watches, with the Anthropic key kept in Credential Manager; a spike confirms WinUI 3 under NativeAOT first. | Proposed |
