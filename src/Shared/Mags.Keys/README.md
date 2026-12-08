# Mags.Keys

The cloud services' API keys in Windows' Credential Manager, which the background app and the UI executable share, so that one code keeps a key (DATA-15, DATA-25): the background app reads it for the one request that needs it, and `mags key` and the settings window's Anthropic Key page write and delete it. What it is is `docs/voice-llm-allow-list.md` "The Keys".

## Entry Points

- `IKeyStore`: whether a key is kept, reading it, keeping it and forgetting it, so that a test stands in for Credential Manager.
- `CredentialKeyStore`: the store in Credential Manager, through `CredReadW`, `CredWriteW`, `CredDeleteW` and `CredFree` with `LibraryImport`. A key is read from the credential's own memory and written from the stack, zeroed once used, so that no managed buffer holds its bytes.
- `ApiKeys`: the services (`Anthropic`), the credentials' names (`Mags/anthropic`, and the old name's), and each key's shape (`HasShape`).
- `KeyStoreException`: Windows refused a call; its message names the call and Windows' error code alone, never a key.

## Boundaries

- **References**: nothing, so that the UI reaches none of the backend's code (`docs/app-wiring.md` "The Projects").
- **Referenced by**: `Mags.Voice`, and through it the background executable, and `MagsUI`.
- **The UI never reads a key** (DATA-25): its page writes and deletes alone, and whether a key is set is the background app's to say.
