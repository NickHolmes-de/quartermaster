# Speak Dynamic Text Through Azure's Neural Text-to-Speech

## Status

Superseded by 0015, 2026-11-29.

## Context

From Phase 2 the app speaks. Fixed callouts are prerecorded clips, so that they play at once. Dynamic text, such as an answer or a debrief, goes through text-to-speech (`docs/brief.md` "Voice"). The brief leaves open whether that runs in the cloud or on the PC, with Piper and Kokoro named, and recommends the cloud, since the LLM is already a cloud call and its voice is better (`docs/brief.md` "Open Points"). Everything works without the cloud (`docs/brief.md` "The LLM's Place"). A service or a native library is the developer's decision. The task was #133.

**Dynamic text comes only from the LLM.** An answer and a debrief are both words the LLM writes from figures the code worked out. So without a key, or offline, there is no dynamic text to speak. A local voice would speak only when the LLM answers and the voice service doesn't.

**The requirements a cloud voice must meet:**

- **It must not train on what it is sent by default**, and this ADR names what it keeps (CLOUD-2).
- **The text goes as plain text, never inside markup such as SSML** (CLOUD-11), so that text from the game can't change what is spoken or how (T38).
- **There is one request for each answer spoken** (CLOUD-5). So the first sound comes soon only if that one response streams, and calling the service once for each sentence is ruled out.
- **The host is named in the code, and no redirect is followed** (CLOUD-1). Nothing retries (CLOUD-3). A request is cancelled after 15 seconds (CLOUD-4).
- **It is called without a package**, from NativeAOT, as ADR 0012 calls the LLM.

**The cloud services**, from their own documentation, read on 2026-11-29. None could be measured, since the developer has no key for one. None of them publishes its time to the first sound, except ElevenLabs.

| | Azure AI Speech, neural | Google Cloud, Chirp 3 HD | ElevenLabs, Flash v2.5 | OpenAI, `gpt-4o-mini-tts` | Amazon Polly, neural |
|---|---|---|---|---|---|
| Trains on what it is sent, by default | No: "neither input text nor output audio content is stored in Microsoft logs" for real-time synthesis | No: it logs no text or audio, and doesn't train without permission | **Yes**, until an opt-out in the account; it keeps data "as long as needed" | No; it keeps abuse logs for 30 days | **Yes**, until an AWS Organizations opt-out policy |
| Plain text | **No**: the REST API takes SSML only, for its prebuilt voices | Yes: `input.text`, with SSML in a field of its own | Yes, but it reads `<break>` tags in the text | Yes | Yes: `TextType=text` |
| Streams in one request | Yes: the response plays as it arrives, as raw PCM | Only over a bidirectional gRPC call; REST returns the whole audio | Yes: HTTP, or a WebSocket | Yes: chunked | Yes; bidirectional only through the SDK |
| The key | One header, `Ocp-Apim-Subscription-Key` | An OAuth token from a service account; an API key is not confirmed | One header, `xi-api-key` | One header, `Authorization` | AWS SigV4 signing |
| Price per million characters | $15; free tier 0.5 M a month | $30; the first 1 M free | $40 | about $0.015 a minute | $16 |
| An EU region | Yes: a regional endpoint | Yes: `eu-texttospeech.googleapis.com` | Enterprise only | Approved organisations only | Yes |
| Its future | — | — | — | **Shut down on 6 January 2027**. Its replacement is a realtime LLM on a WebSocket, which may reword what it is given to say. | — |

- **ElevenLabs and Polly fail CLOUD-2**, since both train on what they are sent unless the account opts out.
- **OpenAI's speech endpoint shuts down** within weeks.
- **Azure and Google pass CLOUD-2.** Azure fails CLOUD-11 as it is written, since it takes only SSML. Google passes it, but it streams only over bidirectional gRPC, its key is not confirmed, and it costs twice as much.

**What a debrief costs.** CLOUD-6 bounds a spoken answer at about 200 words, which is about 1,100 characters. On Azure that is about $0.017, and on Google about $0.033. The worst hour CLOUD-7 allows, 60 answers spoken, is about 66,000 characters: about $1 on Azure.

**The local models were measured** on the developer's PC with the game closed. Each was checked against its published SHA-256 and kept outside the repo, and ran through sherpa-onnx's prebuilt tool (Apache-2.0, with a C API for both). Two texts were made up: a first sentence ("Session over, two hours and ten minutes in the Cutlass.") and a debrief of five sentences and 283 characters. Each was run five times. The time to the first sound is the synthesis of the first sentence, since sherpa-onnx hands each sentence back as it is done. The working set is the process's peak, with the model loaded.

| Model | File | First sentence, median, 4 threads (2) | Debrief, 18 s of speech, 4 threads (2) | Processor time, debrief | Peak working set |
|---|---|---|---|---|---|
| Piper `en_GB-alan-medium` (sherpa-onnx 1.13.8) | 63 MB | 0.08 s (0.10) | 0.32 s (0.44) | 2.0 s | 218 MB |
| Kokoro v1.0, fp32 (sherpa-onnx 2.0.3) | 326 MB | 0.43 s (0.64) | 2.4 s (3.5) | 10.6 s | 583 MB |
| Kokoro v1.0, int8 (sherpa-onnx 2.0.3) | 114 MB | 1.67 s (1.79) | 9.2 s (9.9) | 31.5 s | 393 MB |

- **The developer listened to the three debriefs**, and judged none of them good, with Piper preferred.
- **Kokoro's int8 model is four times slower** than its fp32 model on this CPU.
- **Piper needs espeak-ng to turn words into sounds.** sherpa-onnx 2.0 dropped espeak-ng, so a Piper voice there needs a lexicon of its own, and Kokoro's lexicon uses symbols Piper's voices lack. sherpa-onnx 1.x still carries espeak-ng, which is GPL-3.0. Piper's own maintained release is GPL-3.0 too. The licence of the `alan` voice's dataset could not be confirmed.
- **Kokoro, its voices and sherpa-onnx are Apache-2.0.**
- **Loading takes about 0.7 seconds** for Piper and about 1 second for Kokoro, with the files in Windows' file cache.

## Decision

**Dynamic text is spoken by a neural voice of Azure AI Speech, one streamed REST request for each answer, from a region in the EU. The fixed clips are made once by the same voice. When the voice can't be reached, a fixed clip says so. No local model is used.**

- **The request** is an HTTPS `POST` to the region's `tts.speech.microsoft.com/cognitiveservices/v1`, the host named in the code (CLOUD-1), with the key in `Ocp-Apim-Subscription-Key`. It goes through .NET's own `HttpClient`, with redirects off and nothing retried, and is cancelled after 15 seconds (CLOUD-3, CLOUD-4). It adds no package.
- **The body is a fixed SSML envelope the code writes**: `<speak>`, then `<voice>` with the voice's name, around the text. Nothing else of SSML is used. The text is cleaned of the characters GAME-13 replaces, and then `&`, `<`, `>`, `"` and `'` are escaped, so that nothing in it can open an element or change how it is spoken. This needs CLOUD-11 changed: from "never inside markup", to "never as markup, inside no envelope but the fixed one the code writes, with the text escaped". That change is made when this ADR is accepted.
- **The audio comes back as raw PCM**, 24 kHz, 16-bit mono (`raw-24khz-16bit-mono-pcm`). It is played as it arrives, so that the first sentence is heard while the rest is still being made. A response larger than a bound the code names is refused (CLOUD-9).
- **One request for each answer** (CLOUD-5). The LLM's whole answer is checked first (CLOUD-10), and then sent in one request.
- **A pay-as-you-go (S0) resource**, not the free tier, since Microsoft's terms grant the use of the audio to the paid tier only. The player sets its spending limit (CLOUD-8).
- **The voice** is a British English neural voice, chosen by the developer by ear once #141 can call it. It is named once in the code, so that the clips and the answers use the same voice.
- **What Azure keeps** (CLOUD-2): nothing of the text or the audio of a real-time request, as Microsoft states. It does count the characters billed.
- **The fixed clips** are made once, by the same voice, through the same client: a command of the app's own writes each clip of a list in the repo to the app's folder under `%LOCALAPPDATA%`. So the callouts and the answers sound alike, and the clips play with no cloud call. Which clips there are, and how a number is spoken with them, is #136's design.
- **The clips stay on the PC, never in the repo.** Microsoft grants their use to the paid customer, but says nothing of handing them on under the MIT licence. A clip of a published voice would also have to name its speaker (DEV-12). Whether clips ship with the app is decided with publishing.
- **When the voice can't be reached**, or fails, its exchange ends, and a fixed clip says the answer could not be spoken (CLOUD-3). Without a key, or offline, the LLM can't answer either, so the fixed phrases and the callouts are all that speak, and they need no cloud.

## Alternatives

- **Google Cloud's Chirp 3 HD voices.** Not chosen, but the first choice if CLOUD-11 is to stay as it is. It takes plain text, keeps nothing and doesn't train on it, and has an EU endpoint. But it streams only over a bidirectional gRPC call, which the app's gRPC code (ADR 0004) doesn't yet make. An API key is not confirmed, so the app might have to sign tokens for a service account. And it costs twice as much as Azure. Its REST call returns the whole audio, so a debrief would wait for all of its synthesis before the first sound.
- **A local model, Piper or Kokoro, through sherpa-onnx's C API.** Not chosen. The developer judged neither good enough for answers and debriefs. Kokoro fp32 takes 0.4 seconds to the first sentence and 583 MB while loaded, and Piper adds espeak-ng under GPL-3.0, or a lexicon of its own. It would speak only when the LLM answers and the voice service doesn't, which a fixed clip covers. It stays the choice if a cloud voice is ever ruled out: Piper for speed, Kokoro fp32 for its voice. Either is measured beside the game first, as ADR 0013's model was.
- **A local model as a fallback beside Azure.** Not chosen: it would cost 200 to 600 MB and a native library, pinned and checked (DEV-13), for a case that one fixed clip covers. It would also speak in a second voice.
- **ElevenLabs.** Not chosen: it trains on what its API is sent unless the account opts out, which CLOUD-2 forbids. It keeps data without a fixed period, and its free tier's audio is non-commercial and must name it.
- **Amazon Polly.** Not chosen: it trains on what it is sent unless an AWS Organizations policy opts out, which CLOUD-2 forbids. Every request is signed with SigV4.
- **OpenAI's `gpt-4o-mini-tts`.** Not chosen: its endpoint shuts down on 6 January 2027. Its replacement is a realtime LLM, which could reword a figure it is given to say (CLOUD-10).
- **Windows' own voices** (SAPI). Not measured: they need no download and no key, but they are older voices than any above. Calling them means COM interop, which is AOT-clean only with source-generated COM.
- **One request for each sentence**, so that a service without streaming starts sooner. Not possible: CLOUD-5 allows one request for each answer spoken.

## Consequences

- No package and no native library is added for speaking. Voice's working set grows only by the audio buffered while an answer plays.
- CLOUD-11 is changed as the Decision says, and `docs/security/cloud-services.md` with it, when this ADR is accepted.
- The player needs a second key, for Azure, beside the LLM's, kept by Windows (DATA-15, #140), and a resource on the pay-as-you-go tier.
- An Azure Speech key is 32 hexadecimal characters with no prefix, which gitleaks' default rules miss. So `.gitleaks.toml` needs a rule for it, checked against a made-up key (DEV-14).
- Speaking costs about $0.017 a debrief, and at most about $1 in the worst hour CLOUD-7 allows.
- The time to the first sound is not known until #141 measures it, since no key was at hand. If it proves too slow beside the game, Google's streaming call is the next to try.
- If CLOUD-11 is kept as it is, this ADR is not accepted, and Google's Chirp 3 HD is proposed in its place.
- The clips are made on the PC, with the player's key, so a player without a key has no clips. That does not matter for the developer's own use, and is settled with publishing.
- The measurement of the local models can be repeated on a later release: sherpa-onnx's `sherpa-onnx-offline-tts`, the same two texts, 4 and 2 threads, five runs each.
