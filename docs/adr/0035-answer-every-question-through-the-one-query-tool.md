# Answer Every Question Through the One Query Tool

## Status

Folded into docs/voice-llm-views.md "The Store's Query", 2026-12-10.

## Context

The developer asked for this on 2026-12-04, in the session of #397, after its runs: one tool that reads everything, rather than `query` beside the fixed tools.

ADR 0025 offers `query` beside the fixed tools, and `docs/crew-member.md` "The Fixed Tools" plans for a fixed tool to leave only where the measure shows its questions answered as well through `query`. #397 measured that two ways (`docs/crew-member.md` "What Withholding Each Tool Measured"):

- **Each of the ledger's ten tools withheld alone**: only `recent_runs` did as well. But 10 of the 14 misses never called `query`: the model took the nearest fixed tool left. Of the lines that called `query`, 16 of 20 were right.
- **All ten withheld at once**, `query` the ledger's only tool: 21 of 30 right in each of two runs. `query`'s figures were right in 47 of the 50 answers outside `ledger_status`, whose facts no view holds, and `usual_fuel`, whose questions went to `hydrogen_at_this_burn`. Five more were cut by the number check with right figures (#415, #257). What it got wrong was a measure across two views, the profit after running costs, which the spike (#391) also missed.
- **The cost**: the first request fell from 8,957 input tokens to 5,592; the first sentence came about 0.4 s later (2,149 against 1,760 ms), since a query's SQL takes about twice a fixed call's output tokens.

So the misses are of two kinds: the choice between many tools, which one read tool removes, and measures the model composes itself, which a view or function the code writes removes. SQL itself was not what failed: its figures were right where the measure was the views' own. A structured query of the code's own design would own every measure by construction, but could not answer a question nobody foresaw, which is why `query` exists (ADR 0025).

## Decision

**The LLM answers every question through `query` alone, and every measure, match and reading the code defines is a view, a column or a function `query` reads, so that the model chooses only between reading and acting.**

- **One read tool**: `query` replaces the ledger's ten fixed tools, the five place tools and the three live readings. `game_action` stays a tool of its own, and so do the typed actions (ADR 0028): reading and acting stay apart, so that a query's result, text from the game, can never carry out an action in the same exchange (GAME-16).
- **The measures are the code's**: each measure whose definition matters is a view's column or a function written in the code, never a sum the model composes: the profit after running costs, the spread with its least count, the fuel a leg usually takes from where the player is to the target, the ledger's state (open runs, what is kept apart, what waits for a label), and hours flown. `pooled_rate`, `median()` and `percentile_cont()` stay as ADR 0025 has them. The ground rule holds: the code computes every figure, and the LLM chooses which.
- **The places**: a place's name is matched by a function the code registers, as the place tools match it today, so that a misspelt name still finds its place; a distance is a function over positions in a table no view reads; the nearest place with a service is a query ordered by that distance.
- **The live readings**: the player's and the ship's state are views of `now`, each figure rounded and banded as `player_status` and `ship_status` give it today; the hydrogen at this burn is a column the code works out. The vitals then leave in a query's result, rounded and banded, in the exchange that asked for them: DATA-23 is rewritten to say so.
- **The fixed notes** ("your own past payments, not today's prices", "some costs have no kind yet", the bands' words) are a view's column or a sentence of `query`'s description.
- **The order**: a spike measures this over a made-up store before the decision is accepted, as #391 did for ADRs 0025 to 0027. Once accepted, each view and function is a task, and the fixed tools leave together once the measure set answers through `query` as well as it does today.
- **Supersedes** ADR 0025's "One tool, `query`" in its point that the fixed tools that stay keep their own, ADR 0027's "Never in a view" for the vitals and the crime stat, and ADR 0033's "The live readings" in its point that the vitals leave only through `player_status`.

## Alternatives

- **`query` beside the fixed tools, a tool leaving once measured as well** (ADR 0025, "The Fixed Tools"). Not chosen: #397 showed the choice among many tools is itself a cause of misses, and a tool withheld alone measures that more than it measures `query`.
- **The ledger's tools through `query`, the place tools and readings kept.** Not chosen: it keeps nine tools and their schemas in every request, and the choice between them, for a gain the place tools and readings would give too.
- **A structured query tool**: JSON with enums for the source, the filter, the grouping and a named measure. Not chosen: it owns every measure by construction, but can express only what was foreseen, and is a language to design and keep, where models already write SQL well; the views and functions give the same ownership of the measures.
- **One tool that reads and acts.** Not chosen: GAME-16 keeps an action out of any exchange that has read text from the game, which needs the two apart.

## Consequences

- Each request offers `query`, `game_action` and the typed actions: the cached prefix shrinks by most of today's tool schemas, though `query`'s description grows with the views and functions it lists.
- The model's choice is between reading and acting, so a question can no longer go to the wrong fixed tool.
- About 0.4 s more before the first sentence, from the SQL's output tokens, within the half second `docs/crew-member.md` "The Cost and the Latency" allows a query, and over the 0.3 s #397's bar allowed one tool's replacement.
- The measures move from `LedgerQueries`, `PlaceQueries` and `ReadingQueries` into views and registered functions, each tested against the answer the fixed tool gives today; ADR 0033's rule, every tool reads the store, holds with one tool.
- A view of the vitals widens the allow-list: DATA-23, the threat model's T26 and `docs/voice.md` "The Allow-List" change, and a test keeps the vitals out of every view but theirs.
- A question the views and functions can't answer is said as not in the books, and is a view to add, not a tool.
- The place tools' move with the milestone The Universe becomes functions over the universe's tables, not tools over them.
- When accepted, `docs/crew-member.md` "The Store and Its Queries" and "The Fixed Tools", `docs/voice.md` "The Ledger's Queries as Tools", "The Places as Tools", "The Game's Readings as Tools" and "The Allow-List", and `docs/security/player-data.md` DATA-23 state it.
