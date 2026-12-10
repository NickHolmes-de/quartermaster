# Speak Locally with Kokoro Through sherpa-onnx

## Status

Accepted, 2026-11-29. Its "Loaded only when it can be needed" point is superseded by 0017. Its "No word is skipped silently" point was superseded by 0020, which 0021 superseded, so it holds again. Folded into docs/voice-speaking.md "The Speaking Voice", 2026-12-10.

## Context

From Phase 2 the app speaks. Fixed callouts are prerecorded clips, so that they play at once. Dynamic text, such as an answer or a debrief, goes through text-to-speech (`docs/brief.md` "Voice"). Everything works without the cloud (`docs/brief.md` "The LLM's Place"). A native library is the developer's decision. The task was #133.

**This replaces ADR 0014, still proposed**, which chose a cloud voice from Azure AI Speech. The developer turned it down: a player would need an Azure account and a key, beside the LLM's, and Azure is not a service that gamers have or would set up. The measurements and the comparison of cloud services are in ADR 0014's Context, and are not repeated here. In short:

- **ElevenLabs and Amazon Polly train on what they are sent by default** (CLOUD-2).
- **OpenAI's speech endpoint shuts down on 6 January 2027.**
- **Azure and Google each need an account of their own**, which is the same hurdle.
- **Anthropic offers no speech output.** Claude's own voice mode speaks through ElevenLabs.
- **Windows 11's natural voices are not open to other apps.** An unofficial adapter reaches them, and breaks with Windows' updates.

**The voice.** The developer listened to the same made-up debrief in Piper's `en_GB-alan-medium` and in ten of Kokoro v1.0's English voices, and chose Kokoro's `bf_isabella`, speaker 22 in the model's metadata. Kokoro's British male voices were the worst of them.

**What Kokoro costs**, measured with ADR 0014's texts through sherpa-onnx 2.0.3's prebuilt tool, with the game closed. The time to the first sound is the synthesis of the first sentence, since sherpa-onnx hands each sentence back as it is done.

| Model | Files | First sentence, median, 4 threads (2) | Debrief, 18 s of speech | Processor time, debrief | Peak working set | Load |
|---|---|---|---|---|---|---|
| Kokoro v1.0, fp32 | 326 MB model, 28 MB voices, 6 MB lexicon | 0.43 s (0.64) | 2.4 s (3.5) | 10.6 s | 583 MB | about 1 s |
| Kokoro v1.0, int8 | 114 MB model | 1.67 s (1.79) | 9.2 s (9.9) | 31.5 s | 393 MB | about 1 s |

- **The int8 model is four times slower** on this CPU, so it saves memory only at the cost of the first sound.
- **sherpa-onnx skips every word that is not in its lexicon, silently.** "Everus" and "aUEC" were missing from the debrief the developer heard. So were "Lorville", "ArcCorp", "microTech" and "Stanton", while "Hurston", "Crusader", "Orison", "Cutlass", "VTOL" and "quantum" are there. A second lexicon file of the game's words, in Kokoro's symbols, fixed each word tried: "Everus Harbor", "Lorville" and "aUEC" were then spoken.
- **Digits are skipped the same way.** "You made 41,000 aUEC" lost its number, while "forty-one thousand" was spoken.
- **Kokoro, its voices and sherpa-onnx are Apache-2.0.** sherpa-onnx 2.0 no longer carries espeak-ng, which is GPL-3.0.
- **sherpa-onnx's C API** creates a voice from its files (`SherpaOnnxCreateOfflineTts`), and calls back with each sentence's samples as they are made (`SherpaOnnxOfflineTtsGenerateWithCallback`). It can be called with source-generated `LibraryImport` and an `UnmanagedCallersOnly` callback, both AOT-clean.

## Decision

**Dynamic text is spoken on the PC by Kokoro v1.0's fp32 model with the `bf_isabella` voice, through sherpa-onnx's C API in the background app's process, and the fixed clips are made by the same voice. No cloud service speaks.**

- **The model** is Kokoro v1.0 in fp32, as sherpa-onnx publishes it (`kokoro-multi-lang-v1_0`), with its British English lexicon (`lexicon-gb-en.txt`). The voice is speaker 22, `bf_isabella`, named once in the code, so that the clips and the answers use the same voice.
- **Four threads**, on the CPU only, so that the GPU is left to the game. Speech-to-text and speaking never run at once, since an answer is spoken only after its command is recognised and the LLM has answered.
- **Spoken as it is made**: each sentence's samples are played as soon as sherpa-onnx hands them back, so that the first sentence is heard while the rest is still being made. A debrief is made about seven times faster than it is spoken.
- **Loaded only when it can be needed.** Dynamic text always follows a call to the LLM, which takes seconds. So the model is loaded as an exchange with the LLM starts, alongside that call, and freed two minutes after the last answer is spoken. Its 583 MB is held only around an answer, never through a whole session with voice on.
- **The game's words have a lexicon of their own**, in the repo: each place, ship, faction and term the game uses that Kokoro's lexicon lacks, in Kokoro's symbols. It is passed beside Kokoro's lexicon. A test holds the words the app is known to say, such as each stop's name, so that a word added to the game's text is added to it too.
- **No word is skipped silently.** Before the text is spoken, the code looks up each word in the two lexicons. A word in neither is spelled out letter by letter, and the app's log counts it without naming it, since the word can be text from the game.
- **Numbers reach the voice in words.** The code writes each figure out in words before it is spoken, so that no figure is skipped. The LLM still writes no figure of its own (CLOUD-10).
- **Text from the game** is cleaned of the characters GAME-13 replaces before it is spoken. Kokoro reads no markup, so no text can change how it is spoken.
- **The fixed clips** are made by the same voice on the PC: a command of the app's own writes each clip of a list in the repo to the app's folder under `%LOCALAPPDATA%`. They need no key, so every player can make them. They stay out of the repo, since any copy can make them again. Which clips there are, and how a number is spoken with them, is #136's design.
- **Pinned and checked** (DEV-13): sherpa-onnx's release 2.0.3, its `win-x64-shared-MT-Release` build. Its `sherpa-onnx-c-api.dll` (SHA-256 `db8966222b5304710acc1705665767633afba463d9be327c580e25e71ea603aa`) and `onnxruntime.dll` (`7f66f939a881baf4f46a2216496798edf4a1429878b646d12674aa62f27d8a25`), 23 MB together, ship beside the executable, published with it by `scripts/publish.ps1`. The model files are placed in the app's folder by hand, as `whisper.cpp`'s model is (ADR 0013): `model.onnx` (`b40f62b166ac8164b0627ef48a0b358eda0985e272fb03ef5252e7206305da11`), `voices.bin` (`1c5a5b983d3d50d8586d437a51f3faa2da7919ce76a013c081e65671a3447c29`), `tokens.txt` (`6ebb6bb288f20f3ae8d004d3c2ca27697da27c037d75e81a60e2a6a663f95425`) and `lexicon-gb-en.txt` (`c4cbb37316f62210dff52718a7afcaae24f50c032cc75ab47ae67b831d1049e7`). Each is checked before the first is loaded.
- **When it can't speak**, because a file is missing or fails its check, dynamic text is not spoken, and the tray says why. The fixed clips already made go on playing.

## Alternatives

- **A cloud voice from Azure AI Speech** (ADR 0014). Not chosen: a player would need an Azure account and a second key, which gamers don't have. It stays open as an option to add later, for players who want a better voice.
- **Google Cloud's Chirp 3 HD**: the same hurdle of an account of its own, and it streams only over a bidirectional gRPC call.
- **ElevenLabs**, the voice service gamers know best. Not chosen: it trains on what its API is sent unless the account opts out, which CLOUD-2 forbids.
- **Kokoro's int8 model**, to save 190 MB. Not chosen: it takes four times as long, 1.7 seconds to the first sentence.
- **Piper**: 0.08 seconds to the first sentence and 218 MB. Not chosen: the developer preferred Kokoro's `bf_isabella` to Piper's voice. Piper also needs espeak-ng, which is GPL-3.0, or a lexicon of Piper's own symbols, which sherpa-onnx doesn't publish.
- **Keeping the model loaded while voice is on**, as speech-to-text's is. Not chosen: it would hold 583 MB beside `whisper.cpp`'s 210 MB for a whole session, to save a second of loading that the LLM's call already covers.
- **Windows' own voices.** Not chosen: the old SAPI voices are poorer than any above, and the natural voices of Windows 11 are closed to other apps.

## Consequences

- No key and no account is needed to hear answers and debriefs, beyond the LLM's own.
- With voice on, the background app holds about 210 MB for speech-to-text throughout, and about 580 MB more around each answer, for two minutes after it. #146 measures both beside the game. If an answer's synthesis makes the game stutter, two threads cost about 0.2 seconds more to the first sentence.
- An answer costs about 0.6 seconds of processor time for each second spoken.
- The app ships about 23 MB more of DLLs beside the executable, and the player places about 360 MB of model files in its folder by hand, beside `whisper.cpp`'s.
- The game's lexicon is the app's to keep up. A word it lacks is spelled out rather than dropped, so a gap is heard and can be fixed.
- Spelling numbers out in words is the code's work, and is tested.
- Kokoro and sherpa-onnx are Apache-2.0, so they can be shipped with the app if it is ever published. The clips can be made on any player's PC.
- CLOUD-11 is unchanged, since no cloud service speaks. ADR 0014 is superseded in full when this ADR is accepted.
- The measurement can be repeated on a later release: sherpa-onnx's `sherpa-onnx-offline-tts`, ADR 0014's two texts, 4 and 2 threads, five runs each, and once beside the game.
