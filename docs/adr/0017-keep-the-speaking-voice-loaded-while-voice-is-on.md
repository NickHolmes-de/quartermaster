# Keep the Speaking Voice Loaded While Voice Is On

## Status

Superseded by 0030, 2026-12-03.

## Context

ADR 0015 loads Kokoro as an exchange with the LLM starts and frees it two minutes after the last text spoken, so that its 583 MB is held only around an answer. #146 measured that freeing it does not give the memory back, and #163 looked for a fix. The developer decided in the session of #163, and this ADR replaces ADR 0015's "Loaded only when it can be needed" point only.

Measured with `quartermaster voice measure` on the published app, with both models loaded and freed:

- **The first free leaves about 50 MB** of private bytes, so the app with voice off after voice spoke holds about 80 MB, not 19 MB.
- **Each later load and free adds more**: 2 to 4 MB a cycle, and every few cycles a step of about 90 MB. After 20 cycles the app held about 160 MB over what it held before loading. It does not level off.
- **No fix inside the process gets it back.** Unloading `sherpa-onnx-c-api.dll` and `onnxruntime.dll`, compacting the heaps, `HeapOptimizeResources` and the segment heap together leave about 32 MB. The libraries never free it.

The developer's view: the app is of little use without its voice, so its memory is the cost of the app, and it is more important that memory never grows over a session than that it is small.

## Decision

**The speaking voice is loaded as voice is switched on, on a worker thread, and freed only when voice is switched off, as the speech-to-text's model is (ADR 0013).**

- **Loaded at switch-on** in the background, so that switching on stays quick and the first answer finds it ready. Text that comes before it is ready waits for it.
- **Freed at switch-off**, with the rest of voice. Each switch-off after voice spoke leaves memory the libraries keep, which a restart of the app gives back.
- **No timer and no `Prepare`**: nothing loads or frees the voice between switch-on and switch-off.

## Alternatives

- **Loading around each answer**, as ADR 0015 did. Not chosen: each free leaves memory behind, and it grows with every answer after a quiet two minutes.
- **The voice in a short-lived child process**, whose memory goes when it ends. Not chosen: an extra process, a protocol between the two and the voice to reload before an answer, to save memory the developer accepts as the app's cost.
- **Accepting the growth as a limitation.** Not chosen: memory that grows over a session is the one thing the targets must rule out.

## Consequences

- With voice on, the app holds about 720 MB throughout: about 210 MB for the speech-to-text and about 510 MB for the voice. It stays flat, since nothing is loaded or freed while voice is on.
- No answer or debrief waits for the voice to load, about 1.4 seconds, even when the LLM answers faster than that.
- Switching voice off after it was on leaves about 50 MB that only a restart gives back. The targets of `docs/brief.md` "Runs on Its Own" say so.
- If a later release of sherpa-onnx frees its memory, loading around each answer can be measured again.
