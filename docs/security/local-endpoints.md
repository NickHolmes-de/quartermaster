# Local Endpoints

What every endpoint the app opens on the PC must do: the report page in `[Ledger]`, and the Stream Deck plugin's channel from `[FrontEnds]`. A port on `127.0.0.1` is reachable by every process of every user on the PC and, through DNS rebinding and cross-site requests, by every web page in a browser, so an endpoint listens only on loopback and answers only to what it expects (`docs/security/README.md` "Principles"). Requirements are written as `docs/security/README.md` "How a Requirement Is Written" says; this document's prefix is `LOCAL`. The threats these answer are T9 to T14 and, from `[FrontEnds]`, T30, in `docs/security/threat-model.md`.

## Who Can Reach It

> **LOCAL-1** `[Ledger]` Every endpoint MUST listen on `127.0.0.1` only, never on a wildcard, `::` or another interface (T10).

> **LOCAL-2** `[Ledger]` An endpoint MUST refuse, with an error and nothing else, a request whose `Host` header is not `127.0.0.1` with its own port, so that a rebound name reaches nothing (T9).

> **LOCAL-3** `[Ledger]` An endpoint MUST refuse, with an error and nothing else, a request that does not carry a secret of at least 128 bits drawn from the operating system's random number generator at each start, which only the tray menu's link hands to the browser (T9, T11).

> **LOCAL-4** `[Ledger]` A request that changes anything, such as a label for an unplaced entry, MUST be a POST whose `Origin` header is the endpoint's own origin and which carries the secret; a GET MUST change nothing (T13).

> **LOCAL-5** `[Ledger]` An endpoint MUST NOT send an `Access-Control-Allow-*` header, so that no other origin can read its answers (T9).

## What It Serves

> **LOCAL-6** `[Ledger]` The report page MUST encode every value it writes into its HTML for the place it is written, so that text from the game (a location, a contract's title, a player's name) renders as text and never as markup (T12).

> **LOCAL-7** `[Ledger]` Every answer MUST carry a `Content-Security-Policy` that allows no script, loads nothing from another origin, submits forms only to its own origin and lets no page frame it (`frame-ancestors 'none'`), and `X-Content-Type-Options: nosniff` (T12, T13).

## How It Holds Up

> **LOCAL-8** `[Ledger]` An endpoint MUST bound each request's headers and body to a size it names, and the time it waits for them, and drop a request beyond either (T14).

> **LOCAL-9** `[Ledger]` An endpoint MUST serve its requests apart from the recording, so that no request can stall or stop it (T14).

## The Stream Deck Plugin's Channel

Written in full when Phase 3 is planned.

> **LOCAL-10** `[FrontEnds]` The plugin's channel MUST meet LOCAL-1 to LOCAL-9, and MUST authenticate the plugin before it takes a command, since a command there sends actions to the game, which are then checked as GAME-11 checks a spoken one (T30).
