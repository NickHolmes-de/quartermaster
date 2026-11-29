# Call the Messages API with HttpClient, Without the Anthropic SDK

## Status

Accepted, 2026-11-29.

## Context

From Phase 2 the app calls an LLM for spoken commands that match no fixed phrase, questions about the ledger, and debriefs (`docs/brief.md` "The LLM's Place"). The brief names Claude through the Anthropic API, and leaves open whether the Anthropic C# SDK builds clean under NativeAOT (`docs/brief.md` "Open Points"). The app is one NativeAOT executable with no reflection and no AOT or trim warning (ADR 0001, `CLAUDE.md` "Ground Rules"). A new package is the developer's decision. The task was #131.

**The SDK was checked** in a throwaway project outside the repo: the `Anthropic` package 13.14.0, the newest on NuGet, on the repo's SDK, `Directory.Build.props` and analysers, with `PublishAot` and `InvariantGlobalization` as `src/Quartermaster` has them. The probe made one call with a tool and one streamed call, against a stand-in for the API on the loopback address, so that no key was needed and nothing was billed.

- **With the repo's settings, the publish fails**: `IL2104` and `IL3053`, "Assembly 'Anthropic' produced trim warnings" and "AOT analysis warnings", as errors.
- **Shown one by one** (`TrimmerSingleWarn=false`), the package raises 3,960 warnings: 1,979 `IL2026` and 1,981 `IL3050`. They are its JSON, which goes through reflection-based `System.Text.Json` with no source-generated context. The package marks itself neither trimmable nor AOT-compatible.
- **Published with the warnings let through, it does not run.** The first statement that sets a model throws "Reflection-based serialization has been disabled". With reflection-based JSON switched back on (`JsonSerializerIsReflectionEnabledByDefault`), it fails on the same statement, since a converter it builds by reflection has no native code.
- **The SDK's own issue on AOT support is open** in its repository (`anthropics/anthropic-sdk-csharp` #79).

**Three ways were weighed**, each against the same probe. Sizes are the published executable less a baseline with `HttpClient`, a source-generated JSON context and the stand-in, which the app holds already. The app's executable is 8.1 MB today.

| | The SDK in the app | The SDK in a helper process | `HttpClient` and source-generated JSON |
|---|---|---|---|
| AOT and trim warnings | 3,960; does not run | none in the app; the helper is not AOT | 0 |
| Size it adds | +8.0 MB to the app | a second executable: 88 MB self-contained, 42 MB compressed | +0.5 MB to the app |
| At run time | — | about 55 MB working set while it runs, and a .NET runtime started for it | nothing beyond the app |
| Work | — | the helper, a local channel to it, starting and stopping it | the client: requests, responses, the tool loop, streaming, errors |
| Tool use | — | the SDK's types | the app's own records |
| Streaming | — | the SDK's | server-sent events read line by line |

The SDK in a helper does work. Its retries can be switched off (`MaxRetries = 0` sent one request where the default sent three), it takes an `HttpClient` of the caller's, so that redirects can be refused, and its host can be set. Left unset, it reads its host and key from the environment (`ANTHROPIC_BASE_URL`, `ANTHROPIC_API_KEY`, `ANTHROPIC_PROFILE`), which CLOUD-1 forbids, so each would have to be set in code.

**What the API keeps** (CLOUD-2): Anthropic does not train on what its commercial API is sent by default. It deletes inputs and outputs within 30 days, keeps them up to 2 years when its safety systems flag a request, and keeps feedback the player submits for 5 years (Anthropic's privacy centre, read when this was written).

**The models** for the three jobs, as Anthropic publishes their latency and price. The choice is made by measuring once the calls are built (#135).

| Model | Published latency | Input / output, per million tokens | Suits |
|---|---|---|---|
| Claude Haiku 5.5 | Fastest | $0.10 / $0.50 | A spoken command: one round, one action to pick, the player waiting. A question about the ledger, if it picks the right queries. |
| Claude Sonnet 5.5 | Fast | $2 / $10 | A question about the ledger, if Haiku picks the wrong queries. A debrief, which no one is waiting on mid-flight. |
| Claude Opus 5.5 | Moderate | $4 / $20 | A debrief, only if measuring shows it better than Sonnet. |
| Claude Fable 5.2 | Moderate | $8 / $40 | None: slower and dearer, for long reasoning these jobs don't need, and it requires 30-day retention. |

## Decision

**The app calls Anthropic's Messages API itself, with .NET's own `HttpClient` and source-generated `System.Text.Json`, in the main app and without the Anthropic SDK, as ADR 0004 does for gRPC.**

- **The transport** is `HttpClient` over HTTPS to `api.anthropic.com`, named in the code, with redirects off, Windows' certificate checks on, and the key in `x-api-key` (CLOUD-1). The `anthropic-version` header is pinned in the code, and moving it is a change of its own.
- **Nothing retries** (CLOUD-3). A request is cancelled after 15 seconds and an exchange after 30 (CLOUD-4). A response is read only up to a bound the code names, streamed or not (CLOUD-9).
- **The requests and responses** are records of the app's own, written and read with a source-generated context. Each tool's input schema is written as JSON in the code.
- **The assistant's blocks go back as the JSON they came in**, so that a thinking block's signature, and a kind of block the code doesn't know, survive the next round of tool use unchanged. The code reads a typed view of each block beside it.
- **Tool use** is the app's own loop, at most four requests an exchange (CLOUD-5). Each round's `tool_use` blocks are answered with `tool_result` blocks in one user message.
- **Streaming** reads the response's server-sent events line by line, with no package, so that an answer can be spoken as its first sentence arrives. A call that needs the whole answer first takes it unstreamed.
- **The model is named per job**, in one place in the code, so that measuring can change it (#135).
- **The SDK is reconsidered** only if it ships AOT-clean, with a new ADR.

## Alternatives

- **The SDK in the app.** Not possible: it fails the build with the repo's settings, raises 3,960 warnings when they are let through, and then fails at its first statement.
- **The SDK in a small helper process**, so that the main app stays AOT-clean. Not chosen: it works, but it adds a second executable of 42 to 88 MB, about 55 MB of memory while it runs, a local channel to keep closed to other processes (`docs/security/local-endpoints.md`), and a package, all to make calls the app can make itself in about 0.5 MB. Its host and key would still have to be set in code to keep them out of the environment's reach.
- **The SDK, trimmed and published without AOT.** Not checked further: trimming raises the same `IL2026` warnings, and the app would no longer be one native executable (ADR 0001).

## Consequences

- No package is added, nothing relies on reflection, and the AOT and trim warnings stay at zero.
- The executable grows by about half a megabyte, and voice adds no process of its own for the LLM.
- The client is the app's own code to write and test: the records, the tool loop, the stream, and each way a request can fail. Its tests use made-up responses, as the telemetry's do, since real ones can hold the player's data.
- A feature the API adds is used only once the app's records have it. The calls this app makes (messages, tools, a stream) are a small part of the API, so the records stay small.
- The API version moves only when the code moves it, so a change in the API is met in one place, deliberately.
- The checks above can be repeated on a later release of the SDK: publish one call through it with `PublishAot` and `TrimmerSingleWarn=false`, and count the warnings.
