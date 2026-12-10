# Recognise Speech Locally with whisper.cpp on the CPU

## Status

Accepted, 2026-11-29. Its "Loaded only while voice is on" point is superseded by 0030, since folded; `docs/voice.md` "Loading Voice" governs it.

## Context

From Phase 2 the player speaks to the app on push-to-talk: a fixed list of phrases for common and urgent commands, recognised locally so that they are instant and work offline, and every other phrasing handed to the LLM (`docs/brief.md` "Voice"). The brief leaves open whether speech-to-text runs on the PC or in the cloud, and recommends Whisper through `whisper.cpp` on the CPU, since the clips are short and the game has the GPU (`docs/brief.md` "Open Points"). Voice's models load only while voice is on, and are measured on their own (`docs/brief.md` "Runs on Its Own"). A native library is the developer's decision. The task was #132.

**What was measured.** The prebuilt CPU build of `whisper.cpp` (release `b5907`, `whisper-bin-x64.zip`, SHA-256 `ecca07b2…db582b`), with four English models from the project's Hugging Face repository, each checked against its published SHA-256. All of it was kept outside the repo.

- **The clips**: 12 made-up utterances, 0.8 to 3.4 seconds long, recorded once by the developer at 16 kHz mono and kept outside the working copy (DEV-12). Nine are commands ("Deploy landing gear", "Enable VTOL", "Deploy the gear and enable VTOL", "Eject") and three are questions for the LLM ("How much hydrogen does the Cutlass take to Everus Harbor").
- **How**: each model ran in `whisper-server` on the loopback address, and each clip was sent to it whole, as the app would send a clip at the button's release. The latency is the time from the request to the text. The CPU is the server's processor time over that request, and the working set is the server's, loaded and at its peak. The load time is the one `whisper.cpp` reports, with the model file in Windows' file cache.
- **Two settings were tried.** The encoder normally pads every clip to 30 seconds; `audio_ctx` 750 cuts it to 15 seconds, which is the longest a clip can be (DATA-14). A prompt naming the game's words ("landing gear, VTOL, countermeasures, Cutlass, Everus Harbor…") was tried against none.
- **Twice**: with the game closed, and with the game running in the hangar, where it kept a large share of the processor busy throughout.
- **Right** means the text, lower-cased and stripped of punctuation, equals the phrase word for word. With one speaker and 12 clips, the counts show which settings fail, not an error rate.

**Beside the game**, with the prompt and `audio_ctx` 750:

| Model | File | Load | Latency, median (max), 4 threads | 2 threads | Processor time a clip | Working set, loaded / peak | Commands right | Questions right |
|---|---|---|---|---|---|---|---|---|
| `tiny.en` | 75 MB | 0.09 s | 121 ms (137) | 184 ms (204) | 0.5 s | 127 / 167 MB | 9 of 9 | 2 of 3 |
| `base.en` | 142 MB | 0.14 s | 237 ms (269) | 373 ms (407) | 0.9 s | 207 / 253 MB | 9 of 9 | 3 of 3 |
| `small.en` | 466 MB | 0.44 s | 770 ms (882) | 1,287 ms (1,364) | 2.6 s | 581 / 642 MB | 9 of 9 | 2 of 3 |

**With the game closed**, 4 threads, with the prompt:

| Model | `audio_ctx` 750 | Full 30 s context | Commands right, 750 / full |
|---|---|---|---|
| `tiny.en` | 66 ms (72) | 123 ms (147) | 9 / 9 of 9 |
| `base.en` | 126 ms (141) | 271 ms (293) | 9 / 9 of 9 |
| `small.en` | 434 ms (489) | 904 ms (963) | 9 / 9 of 9 |
| `large-v3-turbo` (q5_0, 547 MB) | 3,545 ms (3,615) | 7,372 ms (7,416) | 8 / 8 of 9 |

- **The prompt is what makes the commands right.** Without it, every model heard "Enable VTOL" as "enable veto" or the like at least once, and `base.en` got 7 of 9 commands. With it, the small models got all 9 in every run.
- **`audio_ctx` 750 halves the latency** of every model. It cost `tiny.en` and `small.en` one question, and `base.en` nothing.
- **Under load, the game did not stutter.** With `base.en` and then `small.en` transcribing a clip every 2 seconds for a minute each, far faster than a player gives commands, the developer saw no change in the game. `base.en` kept a median of 198 ms (max 264 ms) through it.
- **`large-v3-turbo` is too slow** on the CPU for a command, even with the game closed.

**Windows' own speech recognition** (SAPI, through `System.Speech`) was measured on the same clips with its English recogniser, which needs no download.

- **With a grammar of the nine commands**, it gave 8 of 9, and nothing for the ninth. It rejected the three real questions. On clips synthesised by Windows' own text-to-speech, it matched two of the questions to "Lights on" with confidences of 0.56 and 0.43, while it gave three of the real commands only 0.47 to 0.59. So no confidence floor separates the two. It decides within a few milliseconds of the audio's end.
- **Dictation**, for the questions, got almost nothing right ("Eject" came out as "idiot").

**A cloud service was not measured**, since the developer has no key for one. A cloud call does the same work after uploading the clip and waiting on a round trip, and it can't serve the fixed phrases, which must work offline.

**What `whisper.cpp` writes** (R14), read in `src/whisper.cpp` at the release's commit:

- **No file**, in the calls the app makes. Its one file write is a dump of the spectrogram to the working folder, behind a debug flag that the transcribing call passes as off.
- **The text to standard output**, but only with `print_realtime` or `print_timestamps` on.
- **Its log**, through the callback `whisper_log_set` installs, names the prompt's tokens and each decoded token at debug level.

**The microphone**, as found while recording the clips:

- **Windows' microphone privacy settings decide per app.** A process they deny gets `E_ACCESSDENIED` (0x80070005) from WASAPI's `IAudioClient::Initialize`, and a bare `MMSYSERR_ERROR` from winmm's `waveInOpen`, which names no cause.
- **WASAPI in shared mode** with `AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM` delivers 16 kHz mono 16-bit samples straight from the default microphone, so that the app needs no resampler of its own.

## Decision

**Speech-to-text runs on the PC, through `whisper.cpp` on the CPU, with the `base.en` model, a prompt of the game's words and the encoder's context cut to 15 seconds, called in the background app's own process.**

- **The model is `base.en`**: the one that got every command and every question right in every run, at about 0.25 seconds beside the game. `tiny.en` takes half the time but missed a question, and `small.en` takes three times as long for nothing more.
- **Four threads**, on the CPU only, so that the GPU is left to the game. Beside the game, two threads cost about 0.14 seconds more.
- **`audio_ctx` 750**, since no clip can be longer than 15 seconds (DATA-14), and it halves the latency.
- **The prompt** names the fixed phrases' words and the game's ships and places that the player is likely to say, so that the model spells them as the game does.
- **The fixed phrases are matched in the app's code**, on the model's text, lower-cased and stripped of punctuation, against each phrase and its variants. A clip that matches none goes on to the LLM as text. Neither a grammar in the model nor Windows' recogniser is used, since a grammar turns a question into its nearest command. The matching itself is #134's design.
- **Called in-process**, through `whisper.cpp`'s C API with source-generated `LibraryImport`, which is AOT-clean. The clip goes from the capture's buffer to `whisper_full` in memory, and the text comes back the same way (DATA-18).
- **Nothing it says reaches a file or the log** (DATA-19): `print_realtime`, `print_progress` and `print_timestamps` are off, and its log and ggml's go to callbacks that drop every line (`whisper_log_set`, `ggml_log_set`), so that no token of what was said is printed anywhere.
- **Loaded only while voice is on**: the model is loaded when the player switches voice on and freed when they switch it off, so that the app keeps its targets without voice (`docs/brief.md` "Runs on Its Own").
- **Pinned and checked** (DEV-13): the release's DLLs (`whisper.dll`, `ggml.dll`, `ggml-base.dll`, and the `ggml-cpu-*.dll` variants ggml picks from at run time, 10.7 MB in all) and the model file (`ggml-base.en.bin`, SHA-256 `a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002`) are each named by version and SHA-256 in the code. Every one is checked before the first is loaded, since ggml loads its CPU variant itself.
- **The DLLs ship beside the executable**, published with it by `scripts/publish.ps1` from the pinned release. The model is not published with the app, and is placed in the app's folder under `%LOCALAPPDATA%` by hand.

## Alternatives

- **A cloud speech-to-text API.** Not chosen: the fixed phrases must work offline, and the local model already answers in a quarter of a second beside the game. It would also send the player's voice off the PC, and need a service that passes CLOUD-2 and a key of its own (DATA-15). It is reconsidered only if a local model can't run on a player's PC.
- **Windows' own speech recognition, with a grammar of the commands.** Not chosen: it is instant and needs no download, but on the clips it missed a command outright, and its confidence did not separate commands from questions, so a question could become an action. Its dictation is unusable for the questions, so the app would need a second recogniser anyway. It depends on which speech languages the player's Windows has, and on .NET it is a package (`System.Speech`) whose AOT support was not checked.
- **A grammar in `whisper.cpp`** (GBNF), to hold the model to the fixed phrases. Not chosen: it forces every clip into a phrase, so a question to the LLM comes out as a command.
- **`small.en`**: right on every command, but three times as slow, with three times the memory, and it missed a question.
- **`tiny.en`**: about half the latency and memory of `base.en`, but it missed a question in every run with the cut context. It stays the fallback if `base.en` proves too heavy beside the game.
- **`whisper-server` as a helper process**, as the measurement ran it. It would keep a crash in native code out of the recorder, but it opens a local HTTP endpoint that every process of the player's could reach (`docs/security/local-endpoints.md`), and adds a process to start, stop and watch. The model is checked before it is loaded, and the library is in wide use.
- **Building `whisper.cpp` from source**, to link it into the executable. Not chosen: it needs CMake and the C++ toolchain in the build, which is a new build tool, and a pinned release gives the same code.

## Consequences

- With voice on, the background app's working set grows by about 210 MB with the model loaded, and peaks near 255 MB while it transcribes, which #146 measures. With voice off, nothing of it is loaded.
- Each command costs about 0.9 seconds of processor time, spread over a quarter of a second, and nothing between commands.
- The app is no longer one file once voice is used: the executable, about 11 MB of DLLs beside it, and a 142 MB model in the app's folder. A model or DLL that fails its check leaves voice off, with the reason in the tray.
- The model is English only. Another language needs the multilingual `base` model, of the same size, and its own measurement.
- `whisper.cpp` and the models are MIT-licensed, so they can be shipped with the app if it is ever published.
- #134 designs the capture with these findings: WASAPI in shared mode at 16 kHz mono, and a microphone denied by Windows' privacy settings named to the player, since winmm's error doesn't say why.
- The measurement can be repeated on a later release or model: the same clips through `whisper-server`, 4 threads, `audio_ctx` 750 and the prompt, beside the game.
