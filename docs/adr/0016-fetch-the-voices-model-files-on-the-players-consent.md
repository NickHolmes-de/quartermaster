# Fetch the Voice's Model Files on the Player's Consent

## Status

Folded into docs/voice.md "Setting Voice Up" and docs/security/cloud-services.md "The Model Downloads", 2026-12-10.

## Context

Voice needs model files the app does not ship: `whisper.cpp`'s `ggml-base.en.bin`, 142 MB (ADR 0013), and Kokoro's `model.onnx`, `voices.bin`, `tokens.txt` and `lexicon-gb-en.txt`, about 360 MB (ADR 0015). Both ADRs have the player place them by hand in the app's folder, and the speaking voice's go in `kokoro\` (`docs/voice.md` "The Speaking Voice"). The DLLs are no problem: `scripts/publish.ps1` puts them beside the executable.

Placing the files by hand is fine for the developer, but it is the step other players would most likely get stuck on. They have to find the right files, get them into the right folder under `%LOCALAPPDATA%`, and get exactly the version pinned, or voice stays off with "a file failing its check". The developer raised it once #141 was built.

What bears on fetching them in the app:

- **Each file is already pinned** by its SHA-256 in the code (`SpeechFiles`, `SynthesisFiles`, DEV-13), and checked before it is loaded. So a downloaded file can be checked against the same pin before it is kept.
- **The hosts redirect.** Hugging Face serves `ggml-base.en.bin` through its CDN, and GitHub serves a release's assets from `objects.githubusercontent.com`. CLOUD-1 forbids following a redirect, but it is written for a cloud service called with a key, so that the key goes to that service alone. A download sends no key and nothing of the player's.
- **The licences allow it**: Kokoro and its voices are Apache-2.0, sherpa-onnx's packaging of them Apache-2.0, and `whisper.cpp`'s models MIT.
- **Nothing of the player's may leave the PC unasked** (DATA-16): no update checks and no calls the player did not set up. A download the player confirms sends only an HTTP request for a public file.
- **Kokoro's files come as one `.tar.bz2`** (`kokoro-multi-lang-v1_0`) on sherpa-onnx's releases. .NET reads tar but not bzip2, and a new package is the developer's decision. Whether to take the four files one by one from a mirror or to unpack the archive with Windows' own `tar.exe` is left open, as a question.

## Decision

**A console command, `quartermaster setup`, fetches the voice's missing model files from their upstream hosts, only after the player has confirmed what will be downloaded, and keeps each only once it matches the SHA-256 the code pins.**

- **Only on the player's command.** The command runs in a terminal, opened by the player or from the tray. The background app never downloads anything on its own, and nothing is fetched at start, at switch-on or in the background.
- **Show, then ask.** The command lists each missing or failing file with its size and the host it comes from, and the total, and asks once, `[y/N]`, where Enter is no. With redirected input it refuses, as `key set` does, so that no script answers for the player.
- **Only pinned files, from hosts named in the code.** Each download's address is a constant beside its pin. The settings name no host. HTTPS only, with Windows' certificate checks left on.
- **Redirects are followed for these downloads only**, since the pin, not the host, vouches for the file, and no key or player data goes with the request. CLOUD-1 stands for every call that carries a key. A new requirement in `docs/security/` states the downloads' own rule.
- **Checked before it is kept.** Each file is written to a temporary file in the app's folder, checked against its pin, and moved into place only if it matches. One that fails is deleted, and the command says which, by its pinned name. Each download has a size bound, the pinned file's size, so that a host can't fill the disk.
- **Nothing is fetched that is there and passes its check**, so the command can be run again safely, as after an update that moves a pin.
- **Setup ends with a check**: what is in place, then an offer to make the clips (`voice clips`) and to play `voice test-speech`. It may guide the player through the steps that already exist (picking the buttons, the mute key, the Anthropic key), each skippable. The key is still typed by the player, never fetched.
- **Placing the files by hand stays possible**, and the documents still say how, for a player who would rather not let the app download.

## Alternatives

- **Placing the files by hand only**, as today. Not chosen: it is the hurdle that keeps other players from voice, and a wrong file only shows up as a failed check.
- **Shipping the files with the app.** The licences allow it, but the release would grow by about 500 MB for every player, voice or not, and the repo would have to host it. Not chosen.
- **Downloading at the first switch-on, without asking.** Not chosen: half a gigabyte fetched unasked goes against DATA-16 and against acting only on the player's command.
- **Following no redirect**, as CLOUD-1 has it. Not possible: both hosts serve their files through another host.
- **A package to read bzip2.** Not chosen here: a package is the developer's decision, and two ways without one are open (the question this ADR leaves).

## Consequences

- A player who asks for it gets voice set up with one command and one confirmation, and the files are exactly the ones pinned.
- The app gains an HTTP download path besides the LLM's, with its own security requirement and its own test: a file that fails its pin is never kept.
- Moving a model's pin now also moves its address, in the same place in the code.
- The way Kokoro's files are fetched (a mirror's single files, or the official archive unpacked with `tar.exe`) waits on the question this ADR leaves open.
- ADR 0013's and ADR 0015's "placed by hand" stays true as one of the two ways, so neither is superseded.
