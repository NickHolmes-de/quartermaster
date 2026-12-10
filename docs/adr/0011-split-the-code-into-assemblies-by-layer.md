# Split the Code Into Assemblies by Layer

## Status

Folded into docs/app-wiring.md "The Projects", 2026-12-10.

## Context

All the app's code is one project, `src/Quartermaster`, with its layers as folders and namespaces. The layering holds only by care:

- `Ledger` uses only `Logging` and `Scheduling`, because ADR 0010's ledger-owned input keeps it apart from every source.
- `GameState` uses only `Logging`.
- The telemetry code (`Game/Telemetry/`) uses `GameState`, `Logging` and `Game` (`GameInstall`). The `Game.log` code (`Game/GameLog/`) uses `GameState`, `Logging`, `Scheduling` and `Game/Input` (`Press`).

Nothing stops a new `using` from crossing a layer, and two already do:

- `Game/Telemetry/Commands/` holds the `schema` and `watch` console commands, with `FrameFields` and `FrameTally` beside them. They are front-end code, built on `System.CommandLine` and the console, inside the telemetry code.
- `Recordings/SessionSummary` reads a capture through `Capture`, `CaptureContent` and `CaptureRecord` from those commands. So the capture's file format lives with a command, not with the telemetry.

Two things make this matter now:

- The 5.0 telemetry API (milestone "Star Citizen 5.0") will change the telemetry code most. A boundary keeps that change inside it.
- From Phase 3 the report window is a process of its own (ADR 0008). It needs the ledger without the game's sources.

The developer raised the split, starting from the telemetry and `Game.log` code.

## Decision

**The code is split into five projects by layer, each depending only on those below it, and linked into the one native executable as before.**

- **`Quartermaster.Core`** (`src/Quartermaster.Core/`): `Logging`, `Scheduling`, `GameState`, and `Game` without its sources (finding the game, its install, version and process, and `Input`). Its root namespace is `Quartermaster`, so that its namespaces stay as they are.
- **`Quartermaster.Game.Telemetry`** (`src/Quartermaster.Game.Telemetry/`): the telemetry code, with the capture's format, and without its commands. It references `Core`.
- **`Quartermaster.Game.GameLog`** (`src/Quartermaster.Game.GameLog/`): the `Game.log` code. It references `Core`.
- **`Quartermaster.Ledger`** (`src/Quartermaster.Ledger/`): the ledger. It references `Core`.
- **`Quartermaster`** (`src/Quartermaster/`, the executable): `App` with the adapters and the wiring, the console commands (the telemetry ones included), `Reports`, `Labelling` and `Recordings`. It references them all.
- **No sideways references**: telemetry, `Game.log` and the ledger never reference each other, so that a source can change without touching another, and the ledger knows no source.
- **Each project is named after its namespace**, so that the move changes folders and project files, and no namespace.
- **Only what another project calls is `public`**; everything else stays `internal`. `InternalsVisibleTo` names only `Quartermaster.Tests`, never another project of the app's, so that the boundary holds.
- **The libraries set `IsAotCompatible`**, so that the AOT and trim analysers run on them as `PublishAot` runs them on the executable. Only the executable publishes, so `scripts/publish.ps1` and ADR 0001's one executable are unchanged.
- **One test project stays**, `tests/Quartermaster.Tests`, referencing every project, with its folders as they are.
- **The two crossings are fixed first**, in the one project: the telemetry commands move to the console commands, and the capture's format moves into the telemetry code. Then `Core` is split out, and then the telemetry, `Game.log` and ledger projects, one at a time.

## Alternatives

- **Split out only the telemetry and `Game.log` code**, as first raised. Not chosen on its own: both depend on `GameState`, `Logging` and `Game`, which would stay in the executable, and a library can't reference an executable. They need `Core` beneath them either way.
- **Keep one project and add a test of the layers.** Not chosen: a test that reads `using` lines is crude and misses fully qualified names. One that reads the compiled types needs a package (NetArchTest or Mono.Cecil). It also checks only when the tests run, where a project reference fails the build.
- **Split more finely**, such as `Protobuf` and `Grpc` into a project of their own. Not chosen: they are used only by the telemetry code, so a boundary there guards nothing that is at risk.
- **Use `InternalsVisibleTo` between the app's projects**, so that nothing becomes `public`. Not chosen: any project could then reach any `internal` member of another, and the split would enforce nothing.

## Consequences

- A `using` that crosses a layer is a build error, so that the layering no longer depends on care.
- The 5.0 telemetry change lands in `Quartermaster.Game.Telemetry` and its adapter in `App`, and nowhere else.
- The Phase 3 report window can reference `Quartermaster.Ledger` without the game's sources.
- What becomes `public` comes under analyser rules that skip `internal` code under `AnalysisMode=Recommended`, such as argument checks and collection types in signatures. Those are fixed with the move that makes it `public`, a one-off cost.
- Five project files instead of one. The settings they share stay in `Directory.Build.props`, and the packages in `Directory.Packages.props`.
- The code paths that `docs/app.md`, `docs/game.md`, `docs/game-log.md`, `docs/telemetry.md` and `docs/ledger.md` name change with the task that moves the code. `docs/app.md` gains a section on the projects and their references.
