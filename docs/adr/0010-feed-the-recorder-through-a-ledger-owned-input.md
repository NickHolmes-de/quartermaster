# Feed the Recorder Through a Ledger-Owned Input

## Status

Folded into docs/ledger.md "The Raw Events" and docs/app-wiring.md "The Wiring", 2026-12-10.

## Context

The recorder takes the balance and the fuels as readings of the game-state layer. Everything else it takes straight from a source:

- `GameLogEvent`s from `GameLogSource.EventRead`.
- `FrameFacts` from `TelemetryFeed`, and the stream's coming and going.
- `TrackedContract`s.
- `GameDetection`, which it holds itself.

So `Ledger` depends on `Game.GameLog` and `Game.Telemetry`. That goes against ADR 0003's "One game-state layer" point, which says the ledger asks the layer and never a source. It matters now because the 5.0 telemetry API (#45, #51) would otherwise change the ledger's code as well as the sources'.

The question was #69. The developer decided in their answer on #69, as it recommended.

This ADR supersedes ADR 0003 in its "One game-state layer" point only. The layer still holds the game's state and its order of trust. It no longer has to carry the ledger's events.

## Decision

**`Ledger` defines the input it takes, as a C# 15 union of game events, and adapters in `App` translate each source into it, so that the ledger depends on no source.**

- **The union** is the ledger's own. Its cases are what the recorder takes now: the game starting and stopping, a phase change, a zone, a jump, a ship called, a contract, the ship's facts, the stream coming and going, a balance and a fuel reading.
- **The readings come through it too.** The adapter subscribes to the layer's balance and fuels and passes them on as cases of the union, so that `Ledger` uses only its own types.
- **The adapters** live in `App`, where the sources are wired (`docs/app.md` "The Wiring"). Each one is small: it maps a source's type to a case, and holds no ledger logic.
- **The recorder's `switch`** over the union is exhaustive, so that a new case is a compile error until the recorder handles it.
- **It is built before the 5.0 work** (#51), together with the recorder's split (#70), so that the 5.0 change lands in the sources and their adapters only.

## Alternatives

- **Extend the game-state layer** with facts (named strings, such as the ship's class) and events (one-off happenings, such as a jump). Not chosen: one layer for everything, but it grows a second kind of value and an event stream, and its trust rules, made for signals that several sources report, fit one-off events badly.
- **Leave it**, and say in `docs/ledger.md` that the log's lines and the frames' facts come straight from their sources. Not chosen: nothing to build, but the 5.0 change would land in the recorder as well.

## Consequences

- A source can change, or a new one arrive, without touching `Ledger`. Only its adapter changes.
- The recorder can be tested by feeding it cases of the union, without a log, a feed or a detection.
- The adapters are one more small layer in `App`, each with its own tests.
- The game-state layer keeps state only. Events and named facts go to the ledger through its input and never through the layer.
- `docs/ledger.md` "The Context" and "What the Recorder Takes From the Game", `docs/game.md` "The Game-State Layer" and `docs/app.md` "The Wiring" change with the work that builds it.
