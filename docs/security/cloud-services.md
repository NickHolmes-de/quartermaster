# Cloud Services

How the app calls cloud services from `[Voice]`: where a request goes, which services may be chosen, the bounds on how many requests it makes and how long it waits, how it treats what comes back, and how it downloads the voice's model files. From `[Crew]`, also UEX's terms and the daily download of its prices (ADR 0023). Requirements are written as `docs/security/README.md` "How a Requirement Is Written" says; this document's prefix is `CLOUD`. What a request may carry is `docs/security/player-data.md` "What Leaves the PC", and acting on the LLM's choice is `docs/security/the-game.md` "Acting in the Game". The threats these answer are T26, T29, T35, T38, T40, T41 and T42, and from `[Crew]` T43 to T48, in `docs/security/threats-by-boundary.md`.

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

Together, CLOUD-5 to CLOUD-7 bound the worst hour at 60 speech-to-text requests, 240 requests to the LLM of at most 1,024 output tokens each, and 60 answers spoken. `docs/voice-llm-checking.md` "The Cost of the Worst Hour" states that hour's cost from the models' prices and the largest request the app builds, so that the bound is a sum the player can read.

## What Comes Back

What the LLM returns is untrusted input (`docs/security/README.md` "Principles"), and so is any response.

> **CLOUD-9** `[Voice]` The app MUST refuse a cloud response larger than a bound it names, set well above the largest it expects, and a refused or unreadable response MUST end only its exchange, never the app (T40).

> **CLOUD-10** `[Voice]` Every number in an answer the LLM writes, in digits or in words, MUST be one that a query of that exchange returned, or a checked input of a call of that exchange (a count, a period's month); a date MUST be checked as one figure, and passes only as today's date or month, a month a call was made with, or one a query returned. What the player said MUST NOT allow a number. An answer with any other number MUST NOT be spoken, and the player hears a fixed clip saying it could not be checked instead (T38). A value of a computed column of a `query` result whose size equals a number written in the query's own text, outside its comments and with its strings, quoted names and blobs included, MUST NOT be allowed by it, nor any computed value of a query that joins text with `||`, nor any number a column's name holds, so that the model can't pass off a figure of its own as the store's (ADR 0025). So the queries return their figures as they are to be spoken, rounded and with their units, and the LLM never works out a number the app reports (`CLAUDE.md` "Ground Rules").

> **CLOUD-11** `[Voice]` Text sent to text-to-speech MUST be sent as plain text, never inside markup such as SSML, with the characters GAME-13 replaces replaced, so that text from the game can't change what is spoken or how (T38).

## The Model Downloads

`quartermaster setup` fetches voice's model files from their upstream hosts (ADR 0016). A download carries no key and nothing of the player's, so it is not a cloud service's call, and CLOUD-1 does not hold for it; this requirement does.

> **CLOUD-12** `[Voice]` A model file MUST be downloaded only by `quartermaster setup`, only after the player has seen each download's size and host and answered yes in the console, never from redirected input, and only from the address the code names beside the file's pin, over HTTPS with Windows' certificate checks left on. Redirects MAY be followed, and only for these downloads. Each MUST be written to a temporary file of no more than its pinned size, checked against its SHA-256 pin, and moved into place only on a match; one that fails, and any download cut short, MUST be deleted (T42).

## UEX's Terms

What UEX publishes about an app that uses its API, as read on 3 December 2026 from its Terms of Use and Privacy ("Updated: Jul 2, 2026", `uexcorp.space/about/terms`) and its API 2.0 documentation (`uexcorp.space/api/documentation/`). A change to either is a reason to read them again.

What they say that bears on the app:

- **The grant.** The documentation says "You're welcome to use the UEX API in any project, open source or closed, free or paid." A token comes from an app the user creates on UEX's "My Apps" page. The quota is 172,800 requests a day, or 120 a minute.
- **The API's terms** (section 5, "UEX API Terms of Service") bind whoever uses the API. The API is a work in progress (5.2), and UEX may change or remove an endpoint at any time, with "reasonable efforts" to say so in advance by email (5.4). Users keep their applications compatible (5.5). UEX does not guarantee the data's accuracy (5.6), and may "terminate or restrict access to the API for any reason" (5.7). Nothing is said of storing a table, passing it on, attribution or commercial use.
- **The website** is for "personal, non-commercial purposes only" (1.4). The clause names the website, not the API.
- **What UEX keeps.** It collects "IP addresses, browser type, and device information" (2.1), and runs cookies, Google Analytics and Microsoft Clarity on its website (2.2, 2.5). No period is given, and nothing is said of a log of API requests or of tokens. The website's cookie banner says no personal data is collected, which 2.1 contradicts. Questions go to UEX's support address or its contact form (5.10).
- **The whole tables.** `commodities_prices_all`, `items_prices_all` and `fuel_prices_all` each return every terminal's prices at once, take no parameter, and list no authorisation. UEX updates them hourly. The API is served from `api.uexcorp.uk`, not `uexcorp.space`.

What it means for the app:

- **The use is the grant's.** Each player downloads the whole tables with their own token and keeps them on their own PC, for their own questions, passing nothing on. The grant allows that, and no clause forbids it, so the developer found that the terms allow the download (#398).
- **CLOUD-2 is not met for UEX yet.** Its terms say nothing of training on what it is sent, and name the IP address and device information it collects, but not for how long. ADR 0023 chose UEX before its terms were read, so this section names what UEX keeps in the ADR's place, once UEX has said. The developer asks UEX, with the question in #398, which also asks whether the use is allowed, how UEX wants to be named as the source, and whether it wants the token sent. The download is not built until the answer meets CLOUD-2 and is written here. What UEX then keeps is accepted as R16.
- **The token is sent** although the whole tables list none, as ADR 0023 decides and the developer kept (#398): the player's token is their consent, and it ties the download to an app UEX knows, so that its quota and its notice of changes reach the player. The cost is that each request names the player's UEX account.

## The Price Download

From `[Crew]`, once UEX's answer meets CLOUD-2, the app downloads UEX's whole price tables on its own, at most once a day (ADR 0023). It is the first request that the player did not make at that moment; the token they gave is their consent. Its threats are T43 to T48.

> **CLOUD-13** `[Crew]` The price download MUST call only `https://api.uexcorp.uk/2.0/`, at the fixed path of each whole table the code names, never a host or path taken from the settings or a response, with Windows' certificate checks left on and no redirect followed (T43, T44).

> **CLOUD-14** `[Crew]` The UEX token MUST be kept as DATA-15 says and set as DATA-22 says, and sent only with the requests CLOUD-13 names. Without a token, the app MUST make no download (T43, ADR 0023). The secret scan finds a token of its shape as DEV-14 says, checked with a made-up one when the download is built.

> **CLOUD-15** `[Crew]` Each request of the price download MUST be a GET of a whole table's fixed path with no query string or parameter, carrying no header but `Authorization` with the token, `Accept` and `Accept-Encoding`, with cookies switched off. The download MUST be started only by the app's own daily timer, never by the game starting, a session or anything else of play, and never sooner than a random delay of one to three hours after the app starts (T47). So what is asked says nothing of what the player plans, and when it is asked says little of when they play, even when a download is overdue at the start. It is DATA-16's rule, held for this download from `[Crew]`.

> **CLOUD-16** `[Crew]` The app MUST start the price download at most once in any 24 hours, counted from the start of the last attempt whether it succeeded or not, and kept on disk so that a restart starts no other; a time kept that is later than now counts as none, so that a clock set wrong and put right does not stop the download for good. An attempt MUST make at most one request for each table, and a request that fails MUST NOT be retried, by the app or a library it calls through; the last tables stay in use until the next day's attempt (T48). A day-old price is what ADR 0023 accepts, and a retry is a request the player did not consent to.

> **CLOUD-17** `[Crew]` Each request of the price download MUST be cancelled if it has not completed within 120 seconds (T48). A table of a few megabytes takes seconds on a slow line, and a request that hangs would otherwise hold its connection open for good.

> **CLOUD-18** `[Crew]` Each response of the price download MUST be read as a stream and refused once it passes a bound the code names for its table, counted in the bytes after any decompression, and set at four times the table's size measured when the download is built (T45). So the tables can grow with the game, while an endless body, or one that decompresses to many times its size, can't fill memory.

> **CLOUD-19** `[Crew]` A table MUST replace the one kept only once its response was read whole and its `status` was `ok`. Each row MUST be checked: its IDs as whole numbers, its prices as numbers of zero or more and below a bound the code names, and its names as at most 80 characters; a row that fails is dropped and counted, as GAME-10 does. A response refused or unreadable MUST end only that day's download, never the app, and the last tables stay in use (T45).

> **CLOUD-20** `[Crew]` Every name a UEX table holds (a terminal's, a commodity's, an item's) MUST be treated as text from the game: GAME-13's characters replaced before it is printed or spoken (CLOUD-11), and no action the LLM chose carried out from an exchange it has entered (GAME-16) (T46). UEX and its contributors write the names, not the game, so they are no more trusted than a contract's title.
