# Quartermaster.Voice

Voice, both ways: push-to-talk, reading the buttons, capturing the microphone, speech-to-text with `whisper.cpp`, the fixed phrases and carrying out a command, the keys, the LLM with its `query` tool over the store, and what the app says with Kokoro through sherpa-onnx. It holds voice's native interop, so that it stays out of the ledger and the game's sources. Where each part lives is `docs/voice.md` "Where the Code Lives".

## Entry Points

- `PushToTalk`: each press, from the button to the recogniser.
- `Commands/CommandRunner`: a matched phrase carried out.
- `Llm/Answers`: an exchange with the LLM, through `Llm/MessagesClient` (ADR 0012).
- `Speaking/Speaker`: the queue of what is said.

## Folders

- `Audio/`, `Buttons/`, `Phrases/`, `Recognition/`: from a press to text.
- `Commands/`, `Keys/`, `Llm/`: what is done with it.
- `Speaking/`: what the app says, with `game-lexicon.txt`, which ships beside the executable (ADR 0015).
- `Native/`: Raw Input, WASAPI, `whisper.cpp`, sherpa-onnx and Credential Manager.

## Dependencies

- **References**: `Quartermaster.Core`, and `Quartermaster.Store` for the LLM's queries (ADR 0025, ADR 0031).
- **Must not reference**: `Quartermaster.Ledger`, `Quartermaster.Places` or the game's sources (ADR 0011). The executable hands it the ledger's figures and the readings through interfaces such as `IStoreQueries` (in `Llm/StoreQueryTool.cs`) and `Llm/IGameReadings`.

## Tests

`tests/Quartermaster.Tests/Voice/`.
