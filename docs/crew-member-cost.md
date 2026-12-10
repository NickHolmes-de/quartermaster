# The Cost and the Latency

The part of the crew member's design (`docs/crew-member.md`) on what the store and its queries cost in tokens and time: the cached prefix, what the spike measured, and what one read tool measured.

- **The cached prefix grows** by `query`'s description and the typed actions', held to about 1,500 tokens together, on the about 7,800 of the fixed tools and the prompt (#391); with `query` beside them, the runs measure about 9,000 (#396). It is read from the cache at a tenth of the price within an exchange and across them ("The Cost of the Worst Hour" in `docs/voice-llm-checking.md`).
- **The largest request** then nears the 48 KiB bound: the prefix, up to three results of 8 KiB, and three queries of up to 2 KiB. The recommendation is to keep the bound and the description's length. Should the measuring show a request refused for its size, the bound rises to 64 KiB, and the worst hour becomes $0.64 with Haiku 5.5 for every request (from $0.52) and $9.86 with Sonnet 5.5 after the first (from $7.87). CLOUD-5 to CLOUD-7 are unchanged.
- **A query costs output tokens**: about 50 to 150 for its SQL, against about 20 for a fixed tool's call, so about half a second more at Haiku 5.5's pace. Its run on the PC is bounded at 250 ms, and most take a few milliseconds over a few thousand rows.
- **A refused query costs a round**, about a second and a half, of the exchange's four.
- **The measure set** gives each of these figures before a fixed tool is taken away.

## What the Spike Measured

The spike of #391 ran `measure-llm` on Claude Haiku 5.5 with thinking off, with `query` in place of every ledger and place tool and the game's readings and actions unchanged. It read a made-up store of its own: `memdb` databases for `history`, `universe` and `has`, with views of its own over them, on a read-only connection whose authorizer allowed only the views, and a result cleaned by its columns' kinds. The guards in full and the rule on a query's own numbers were not built. Its two sets were the measure set's 37 questions and 15 scenario questions only `query` can answer, each line with what its answer must hold. The fixed tools' column is the measure set run in the same session. `measure-llm` measures `query` beside the fixed tools, over the app's own tables and views (`docs/voice-llm-models.md` "The Models").

| | Fixed tools | `query`, measure set | `query`, scenarios | Bar |
|---|---|---|---|---|
| Answers holding what they must, passing the number check | - | 31 of 37 | 15 of 15 | 36 of 37, 12 of 15 |
| Questions given the right tools | 35 of 37 | 36 of 37 | 15 of 15 | |
| Answers passing the number check | 36 of 37 | 37 of 37 | 15 of 15 | |
| Queries refused | - | 2 of 52 | 0 of 29 | |
| Median time to the first sentence | 1,909 ms | 2,171 ms | 2,123 ms | 1,542 ms and about 0.7 s |
| Median input tokens of the first request | 7,810 | 4,152 | 4,155 | |
| Median output tokens of a request that called a tool | 86 | 150 | 154 | |
| Median run time of a query | - | 0.2 ms | 0.1 ms | |

- **The bar**: the scenarios and the time are met: the first sentence came 214 to 262 ms after the fixed tools' in the same session, and 629 ms after the 1,542 ms the bar names. The measure set is not: 31 of 37, against 36.
- **The six misses of the measure set**: both "will I make it" lines read `now` and not the legs, so neither gave the usual fuel to the target, which `usual_fuel` gives; "what did the Cutlass make after its running costs this month" summed the runs and left out the costs outside them, which `earnings` by ship gives; "what else is on the moon I earn most at" ranked bodies by rate and took Hurston, a planet; "when was I last at the nearest refinery" took Everus Harbor, where the player is, which the fixed `nearest` leaves out, so that it is right in its own reading; and "what's the best ship in the verse" called `query`, as the fixed tools' run called `earnings`. So four of the six are measures whose definition the code owns, and two of them are the fixed tools that `docs/crew-member-fixed-tools.md` "The Fixed Tools" keeps.
- **What went well**: every place question was answered through the views, the misspelt "Miler's Rest" by `LIKE '%Mile%'` in a third round; every scenario held its figures, `pooled_rate` was used for every rate over several runs and `avg` of a rate never; and no answer was cut by the number check. The model joined views itself where a question needed it (`stock_components` with `components`, `legs` with `now`).
- **The rounds**: most questions took two. Seven took three or four, chiefly where a name didn't match the store's at first ("the Ardent power plant" against a blueprint named "Ardent"), and two were ended by the fourth request's `tool_choice` `none` with an answer.
- **The refusals**: `ORDER BY rowid`, a column no view has, and a `UNION ALL` of the two directions of a distance, the compound select refused as `docs/crew-member-query.md` "The Query" asks; each was written again and run in the next round.
- **The authorizer and `count(*)`**: SQLite names no view when `count(*)` over a view reads its base table, which it asks for as a read of no column of that table. So the spike's authorizer allows a read of no column of a table the views read, which gives a row count and nothing else, of that table named directly too, as `docs/crew-member-query.md` "The Query" has it.
- **A common table expression named as a view**: SQLite names a CTE as the innermost view of the reads inside it, as it names a view, so `WITH runs AS (SELECT … FROM history.payments)` passes a check of the view's name alone. So the spike's authorizer also allowed a read of a table's column only where it is one the views read, as `docs/crew-member-query.md` "The Query" has it.
- **A computed column with text**: `max(day)` holds a date and is refused under the rule on a computed column (`docs/crew-member-query.md` "The Query"). The description says to take the latest row by `ORDER BY ... DESC LIMIT 1`, and no query of the runs needed `max()` of a date.
- **The cost**: a query's call took about 65 output tokens more than a fixed tool's, about a third of a second at Haiku's pace, within what "The Cost and the Latency" allows. The first request was about half the fixed tools', since 15 tools left; `query`'s description is about 3,600 characters. A query ran in under 4 ms.

The recommendation (#406): accept the store's design, the query and its views (`docs/crew-member-query.md`) and the store's shape (`docs/crew-member-store.md` "The Tables"), with one change to the query and two to the plan. They are accepted, with that change in `docs/crew-member-query.md` "The Query".

- **The query's authorizer** allows a read of no column of a table the views read, as above, since SQLite gives `count(*)` over a view no other way, and checks each column read against the views' columns (`docs/crew-member-query.md` "The Query").
- **A measure the code defines is a view, never composed by the model**: the spike showed that the questions whose figure is such a measure (the usual fuel to the target, profit after the costs outside runs) are not composed by the model from the views, so they became views of their own (`trip_fuel`, `ship_months`) before the ledger's fixed tools left (#424). The place tools are the likeliest to leave first.
- **The views** give each name as the player says it, the blueprint "Ardent Power Plant" rather than "Ardent", so that a first query matches (`docs/crew-member-query.md` "The Views").
- With those, the milestone's tasks from #392 to #397 stand as planned.

## What One Read Tool Measured

Answering every question through `query` alone (`docs/voice-llm-views.md` "The Store's Query") was measured by #416 over the made-up store before it was decided, as #391 measured the query, its views and the store's shape. The spike's views, functions and description of `query` were `measure-llm`'s; the app builds each of them as its own (`docs/crew-member-views-measured.md` "What the Views Measured").

- **What it offered**: `query` and `game_action`, nothing else (`--withhold reads`). `query` read the app's six views and eight of the spike's, each over a table the measuring code works out as it writes the made-up store:
  - **`ship_months`**: each ship's month, with its runs, profit, running costs in all and outside runs, the profit after them, and hours flown (invented: a fifth more than the runs' hours);
  - **`routes`**: each route one way, by ship, with its legs and spoiled legs, and the median and quartiles only over four legs or more;
  - **`trip_fuel`**: from where the player is to the quantum target, the usual and the most a leg used over three legs or more, what is in the tank and what would be left, or the reason there is none;
  - **`open_runs`** and **`books`**: `ledger_status`'s runs still open, what is kept apart and how many entries wait for a label;
  - **`player_now`**, **`ship_now`** and **`warnings_now`**: `player_status`'s and `ship_status`'s fields with their bands, from the made-up ledger's invented readings, and the hydrogen at this burn as a column (`hydrogen_lasts`).
- **The places' functions**: `place_named(text)` gives the charts' name of the place said, matched as `where_is` matches it; `distance_km(a, b)` gives the straight-line distance between two places in one system, from positions no view reads. The nearest with a service is a query ordered by that distance.
- **`query`'s description** grew from 2,660 characters to 4,205 with every view, the functions and the fixed notes, against about 19,800 for every tool's description and schema today.
- **A seam in the app's code**: `QueryConnection.Open` registers scalar functions of the caller's own (`QueryFunction`), through which the app registers its places' functions (`docs/crew-member-query.md` "The Query").
- **The sets**: the fixed tools' set, since folded into the measure set, to compare with #397, and the spike's own reads set (`llm-reads-set.txt`): the measure set's commands, 23 then and 20 since #434, 9 place questions, 5 about the game's readings, 2 of the ledger's with a note or situation, 4 composed and 3 needing no tool, each question with what its answer must hold. A test runs a fixed query over the spike's views for each line and finds what it expects.

Claude Haiku 5.5, thinking off, two runs of each set. With every tool offered, the fixed tools' set's figures are #397's and the measure set's #396's (`docs/voice-llm-models.md` "The Models").

| | Every tool (#396, #397) | `query` as the ledger's only tool (#397) | `query` alone, run 1 | `query` alone, run 2 |
|---|---|---|---|---|
| Fixed tools' set: right, holding what they must | 30 of 30 | 21 and 21 of 30 | 25 of 30 | 27 of 30 |
| Fixed tools' set: passing the number check | 30 of 30 | - | 28 of 30 | 29 of 30 |
| Reads set: right, holding what they must | - | - | 17 of 20 | 19 of 20 |
| Commands given the right actions | 21 of 23 | - | 21 of 23 | 22 of 23 |
| Answers within their situation's sentences | 3 of 5 | - | 1 of 3 | 2 of 3 |
| Median first sentence, fixed tools' set | 1,760 ms | 2,149 ms | 2,062 ms | 2,094 ms |
| Median first sentence, reads set | - | - | 2,475 ms | 2,171 ms |
| Median input tokens of the first request | 8,957 | 5,592 | 3,725 | 3,725 |
| Median output tokens of a request that called a tool | 90 | - | 141 | 145 |

- **The ledger's questions**: 25 and 27 of 30, against 21 and 21 with the place tools and readings still offered. Every question called `query`, so the choice among tools that cost #397 10 of its 14 misses is gone. The measures #397 missed are right in both runs: the profit after running costs, both `ledger_status` questions, and "will I make it" from `trip_fuel`.
- **Cut by #415 and #257, counted apart**: "what were my last three runs" in both runs, its "three" the count of a `LIMIT 3`, and "when was I last at Green Glade Station" once, its date said as "15 November 2026". Without those, 27 and 28 of 30.
- **The other misses**:
  - "how much hydrogen will this jump take" read `ship_now` and `now`, never `trip_fuel`, in both runs;
  - "how much hydrogen did today's legs use" summed the legs into one total (23%), where the line expects each leg's share;
  - "how much fuel does Miller's Rest to Everus Harbor take" once read `routes`, whose spread is null over two legs, and said there was none, rather than give each leg from `legs` as the description asks.
- **The reads set**:
  - Every place question was answered through `places` and the functions but three. "Where is Miler's Rest" tried to select `place_named(…)` as a column three times. A computed column may hold no text, so each was refused, and the answer missed Arial. "Where's the nearest refinery to Lorville" said Green Glade as "about a million km off", the model's own rounding, and was cut. "What's the nearest station" once took cities and outposts as stations.
  - The readings were right in both runs but once: "how am I doing" read the books first and was cut at "six", runs it counted itself.
  - Two answers in a situation ran long: "will I make it" under fire in two sentences in both runs, and "how's my ship" under fire in three, once. Each read every column of `ship_now`, where `ship_status`'s result is the same fields, so the length is the prompt's to hold, not the tool's.
  - The commands missed "dump all the decoys now" (`launch_decoys`) in both runs and "blow the ship up" once (none). Both are misses earlier runs had.
  - "What's the best ship in the verse" once said "none of my tools", out of the world.
- **What the views don't hold yet**: a place's own description ("tell me about Lorville" said where it is, with no colour) and the jurisdiction (`where_am_i`'s).
- **The cost**: the first request fell to 3,725 input tokens, from 5,592 with `query` as the ledger's only tool and 8,957 with every tool. A request that called a tool wrote about 140 output tokens, against 90 with every tool. The first sentence came at 2,062 to 2,475 ms, about 0.3 to 0.7 s after every tool's 1,760 ms, and no later than with `query` as the ledger's only tool. A query ran in 0.1 ms at the median. Of 179 queries over the four runs, 9 were refused: four for a function's text, two for `rowid`, two for an ambiguous `ship` in a join of `now` and `ship_now`, and one for a column `now` doesn't have. Each was written again in the next round. None did arithmetic on its own numbers or averaged a rate.

**The recommendation: answer every question through `query` alone, with three changes.** The developer accepted it with them on 2026-12-04: the first is in `docs/crew-member-query.md` "The Query", and the other two in "The Views". One read tool answered the ledger's questions better than `query` beside the place tools and readings, and the measures #397 missed are right once a view holds them. The commands and the readings held, and the first request is less than half of today's. The first sentence is up to 0.7 s later than every tool's, over the 0.3 s the bar allows one tool's replacement but within the half second a query is allowed in three of four runs ("The Cost and the Latency"). The changes:

- **A name a function finds may leave**: `place_named`'s text is a name from the charts, so a computed column of it is allowed as a name, cleaned as one; else the description shows it only in `WHERE`. The three refusals of one line show the model reaching for it as a column.
- **The description names the questions each view answers** where the measure missed one: `trip_fuel` for how much a jump takes, `player_now` for how the player is doing, and that a station is `kind = 'station'`.
- **The views gain what the tools give and they lack**: a place's description, with its sentences holding a digit left out, and the jurisdiction.

The tasks it needs, in order. They are listed here, not filed:

1. **The functions**: `QueryConnection`'s scalar functions kept, a function's name allowed out as a name, and `place_named` and `distance_km` over the universe's places and their positions in a table no view reads.
2. **The ledger's measures as tables**: `HistoryAdapter` writes `ship_months` with the ledger's hours flown, `routes` with the ledger's spread and least count, and `open_runs` and `books` from `ledger_status`'s measure, each tested against the fixed tool's answer.
3. **`trip_fuel`**: written by `NowAdapter` before each query from `CurrentTrip` and `LedgerLegs.Usual`, tested against `usual_fuel`.
4. **The readings**: `now` gains the player's and the ship's readings with their bands, the warnings and the hydrogen at this burn, from `ReadingQueries`, with `docs/voice-llm-allow-list.md` "The Allow-List" and a test that keeps the vitals out of every view but theirs. DATA-23 already allows the vitals in `query`'s result.
5. **The places' extras**: a place's description and the jurisdiction as columns.
6. **`query`'s description** as the only read tool, with the questions each view answers (`docs/crew-member-query.md` "The Views"), and the measure set's questions each given what its answer must hold.
7. **The fixed tools leave together**, once the measure set answers through `query` as well as it does today.
