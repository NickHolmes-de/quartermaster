# Quartermaster.DefaultBindings

The developer's tool that extracts the game's default bindings from its archive into the table `Quartermaster.Core` compiles in (`Game/Bindings/DefaultActions.g.cs`), run by `scripts/extract-default-bindings.ps1` (ADR 0006). It is not shipped, so it is an ordinary JIT executable. How and when to run it is `docs/bindings.md` "The Tool".

## Entry Points

- `Program`: the command line.
- `Extraction`: reads the default profile and writes the table, with its `ExtractionResult`.

## Folders

- `Profile/`: reading the default profile.
- `Table/`: writing the generated table.

## Dependencies

- **References**: `Quartermaster.GameData`, for the archive and CryXmlB (ADR 0018).
- **Must not be referenced** by any project of the app's, since it is not shipped; only the tests reference it.

## Tests

`tests/Quartermaster.Tests/DefaultBindings/`.
