# Cloud Services

How the app calls cloud services from `[Voice]`: where a request goes, which services may be chosen, the bounds on how many requests it makes and how long it waits, how it treats what comes back, and how it downloads the voice's model files. Requirements are written as `docs/security/README.md` "How a Requirement Is Written" says; this document's prefix is `CLOUD`. What a request may carry is `docs/security/player-data.md` "What Leaves the PC", and acting on the LLM's choice is `docs/security/the-game.md` "Acting in the Game". The threats these answer are T26, T29, T35, T38, T40, T41 and T42, in `docs/security/threat-model.md`.

The services are speech-to-text, the LLM and text-to-speech, each called with a key the player holds (`docs/security/player-data.md` "The Keys"). Speech-to-text runs on the PC (ADR 0013), and so does text-to-speech (ADR 0015); a requirement here holds only for the services that are cloud ones, so that what it says of speech-to-text holds only if a cloud one is ever chosen. An **exchange** is all the requests made for one utterance of the player's, or for one debrief.

## Where a Request Goes

> **CLOUD-1** `[Voice]` Each cloud service MUST be called only over HTTPS, at the host the code names for it, never one taken from the settings, with Windows' certificate checks left on and no redirect followed, so that its key goes to that service alone (T35). .NET's `HttpClient` drops the `Authorization` header on a redirect but keeps a custom one such as `x-api-key`.

> **CLOUD-2** `[Voice]` A cloud service MUST NOT be chosen if it trains its models on what its API is sent by default, and the ADR that chooses it MUST name what it keeps of a request and for how long (T26, R12).

## The Bounds on Requests

What a cloud service costs, and how long the player waits, are bounded in the code, so that a model that keeps calling tools, a request that hangs or a loop can't run up a bill or hold an exchange open (T29). Everything works without them (`docs/brief.md` "The LLM's Place"), so a bound reached costs only that exchange.

> **CLOUD-3** `[Voice]` The app MUST NOT retry a cloud request on its own, and MUST switch off the retries of any library it calls through: a request that fails ends its exchange, and the player is told (T29). An answer seconds late is worth nothing in flight, the player repeats a command that still matters, and every retry is a request the player did not make.

> **CLOUD-4** `[Voice]` A cloud request MUST be cancelled if it has not completed within 15 seconds, and an exchange if it has not ended within 30 seconds (T29). A spoken command's round trip takes a few seconds and a 1,024-token answer from a slow model well under 15; an answer later than 30 seconds no longer answers what was asked.

> **CLOUD-5** `[Voice]` One exchange MUST make at most one speech-to-text request, at most four requests to the LLM, its rounds of tool use included, and at most one text-to-speech request for each answer it speaks (T29, T41). A command takes one round, a question two (a query, then the answer), a question across reports three; the fourth bounds a model that keeps calling tools.

> **CLOUD-6** `[Voice]` Each request to the LLM MUST cap its output at 1,024 tokens (T29). A spoken answer or debrief is under 200 words, about 300 tokens, so the cap bounds only a runaway answer's cost and length.

> **CLOUD-7** `[Voice]` The app MUST start at most 60 exchanges with cloud services in any 60 minutes. Once the count is reached, the player hears a fixed clip saying so, the fixed phrases go on working on the PC, and the count falls as the hour rolls on (T29). One exchange a minute, held for an hour, is far above the pace of commands no fixed phrase matches; a count that reaches it is a loop.

> **CLOUD-8** `[Voice]` When the player sets a key, the app MUST tell them to set a monthly spending limit at its service, since only the service can enforce a cap on the bill (T27, T29). The bounds above keep the app's own requests in check; the service's limit also bounds a key that was taken.

Together, CLOUD-5 to CLOUD-7 bound the worst hour at 60 speech-to-text requests, 240 requests to the LLM of at most 1,024 output tokens each, and 60 answers spoken. `docs/voice.md` "The Cost of the Worst Hour" states that hour's cost from the models' prices and the largest request the app builds, so that the bound is a sum the player can read.

## What Comes Back

What the LLM returns is untrusted input (`docs/security/README.md` "Principles"), and so is any response.

> **CLOUD-9** `[Voice]` The app MUST refuse a cloud response larger than a bound it names, set well above the largest it expects, and a refused or unreadable response MUST end only its exchange, never the app (T40).

> **CLOUD-10** `[Voice]` Every number in an answer the LLM writes, in digits or in words, MUST be one that a query of that exchange returned, or a checked input of a call of that exchange (a count, a period's month); a date MUST be checked as one figure, and passes only as today's date or month, a month a call was made with, or one a query returned. What the player said MUST NOT allow a number. An answer with any other number MUST NOT be spoken, and the player hears a fixed clip saying it could not be checked instead (T38). So the queries return their figures as they are to be spoken, rounded and with their units, and the LLM never works out a number the app reports (`CLAUDE.md` "Ground Rules").

> **CLOUD-11** `[Voice]` Text sent to text-to-speech MUST be sent as plain text, never inside markup such as SSML, with the characters GAME-13 replaces replaced, so that text from the game can't change what is spoken or how (T38).

## The Model Downloads

`quartermaster setup` fetches voice's model files from their upstream hosts (ADR 0016). A download carries no key and nothing of the player's, so it is not a cloud service's call, and CLOUD-1 does not hold for it; this requirement does.

> **CLOUD-12** `[Voice]` A model file MUST be downloaded only by `quartermaster setup`, only after the player has seen each download's size and host and answered yes in the console, never from redirected input, and only from the address the code names beside the file's pin, over HTTPS with Windows' certificate checks left on. Redirects MAY be followed, and only for these downloads. Each MUST be written to a temporary file of no more than its pinned size, checked against its SHA-256 pin, and moved into place only on a match; one that fails, and any download cut short, MUST be deleted (T42).
