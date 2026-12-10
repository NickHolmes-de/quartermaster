# Make the Store the Only Source the LLM's Tools Read

## Status

Accepted, 2026-12-04. Its "The live readings" point is superseded by 0035 in what it says of the vitals leaving only through `player_status`. Folded into docs/crew-member-store.md's opening, 2026-12-10.

## Context

The developer asked for this on 2026-12-04, in the session of #166, after weighing whether the crew member's store is a unified store of knowledge with the tools as its interface.

ADR 0026 makes the store one set of SQLite tables in five schemas (`universe`, `has`, `wants`, `history`, `now`), each filled by an adapter from its sources. It says what the store holds and how it is filled. It does not say what the tools read, and today they read different things:

- **`query`** reads the store's views (ADR 0025, ADR 0027).
- **The kept ledger tools**, `earnings`, `usual_fuel` and `fuel_routes` (`LedgerQueries`), read and derive the whole of `ledger.jsonl` at each call, while `history` already holds the same derived model, built by the ledger's own code (`HistoryAdapter`). So the ledger is read two ways, each with its own freshness, and a second derivation runs on every call (`docs/app.md` "Measuring").
- **The place tools** read the store of places, a JSON file, while `PlacesAdapter` copies the same places into `universe.places`. The milestone The Universe already moves them to the universe's file.
- **The live readings**, `player_status`, `ship_status` and `hydrogen_at_this_burn`, read the game-state layer, while `now` holds part of the same state, written before each query, without the vitals.

`docs/crew-member.md` "The Fixed Tools" plans for a fixed tool to leave once the measure set shows its questions answered as well through `query` (#397). A tool that reads another source than `query` does can't be compared like for like, since a difference in the answer may be the source's and not the tool's.

## Decision

**Every tool the LLM calls that answers from what the app knows, `query` and each fixed tool, reads the store and nothing else, and each source is read only by its adapter.**

- **The ledger's tools** compute from `history`, through the ledger's own measures (medians, quartiles with their least counts, pooled rates), never from `ledger.jsonl`. `StoreFill`'s rule decides their freshness, as it decides `query`'s: `history` is built again before a call when the ledger's file has changed since its last build.
- **The place tools** read `universe`'s places, with their names still matched and distances still worked out in code. This is the move the milestone The Universe already plans.
- **The live readings** read `now`, written before the call as it is before a query. The vitals and anything else no view may show go into a table of `now` that no view reads, so that ADR 0027's allow-list and DATA-23 hold: they still leave only through `player_status`, rounded and banded as `docs/voice.md` "The Allow-List" gives them.
- **What a tool adds is code, not data**: a measure's definition, a name matched, a band or a distance. A tool that needs a fact the store lacks gets it by a column or a table filled by an adapter, never by reading the source itself.
- **Not covered**: `game_action`, which acts in the game and reads nothing, and the typed actions, which write the notebook (ADR 0028), from which `has` and `wants` are built again.

## Alternatives

- **Leave the tools on their sources**, as ADR 0026 leaves them. Not chosen: the ledger is read two ways with two freshness rules, each call of a ledger tool derives the whole ledger again, a new source such as 5.0's stream changes tools as well as adapters, and #397's comparison of a fixed tool with `query` mixes the source's difference with the tool's.
- **Remove the fixed tools and answer everything through `query`.** Not chosen: the spike (#391) showed the model doesn't compose the measures the code defines, the usual fuel to a target and profit after the costs outside runs, so `earnings` and `usual_fuel` stay (`docs/crew-member.md` "What the Spike Measured"). This ADR changes what they read, not whether they exist.
- **Put the vitals in a view of `now`.** Not chosen: a view is the allow-list (ADR 0027), and DATA-23 lets the vitals leave only through `player_status`.
- **Keep the parsed ledger in memory for the ledger's tools.** Not chosen: it would be a second copy beside `history`, growing with the ledger, to save a parse that costs about 19 ms over today's ledger (`docs/app.md` "Measuring").

## Consequences

- One freshness rule, `StoreFill`'s, for every answer the LLM is given, and no answer from a fixed tool that a query at the same moment would contradict.
- A new source, or a source that changes (5.0's stream, UEX), changes its adapter only.
- A fixed tool and `query` read the same rows, so #397 compares them like for like, and a tool that leaves takes no data with it.
- The per-call read and derivation of the ledger ends. `history` is built before a ledger tool's call when it is stale, which costs a call after a change what a query after it already costs.
- `LedgerQueries` is rewritten over `history`'s tables, and `history` gains whatever its measures need that its tables lack today. A test checks that each tool gives the same answer over a ledger as it gives today.
- `now` gains a table for the vitals and the other live readings no view shows, and `NowAdapter` fills it. DATA-23's test then covers the table as well as the views.
- The console's `report` command still reads the ledger's file, since it runs without the background app and so without the store. So does the recorder, which writes it.
- When accepted, `docs/crew-member.md` "The Store and Its Queries" and "The Fixed Tools", and `docs/voice.md` "The Ledger's Queries as Tools", state the rule.
