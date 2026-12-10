# The Fixed Tools

The part of the crew member's design (`docs/crew-member.md`) on the fixed tools that read, which have left for `query`, and what withholding each measured.

Every request of Phase 2 stays answerable (`docs/crew-member.md` "The Three Abilities"). The fixed tools that read have left: `query` is the only tool that reads (`docs/voice-llm-views.md` "The Store's Query"), and each request offers it, `ship_build` and `game_action` alone, so that the model chooses only between reading, judging a ship's build, and acting. `ship_build` reads nothing: until the build model exists it gives a fixed note that a build can't be weighed yet (ADR 0040, `docs/voice-llm-views.md` "The Ship's Build").

- **Stay as tools**: `game_action`, and the typed actions once built (`docs/crew-member-store.md` "The Typed Actions"), since reading and acting stay apart (GAME-16).
- **Have left for the views**: the ledger's ten tools (`earnings`, `recent_runs`, `running_costs`, `ledger_status`, `fuel_routes`, `usual_fuel`, `last_visit`, `costs_by_stop`, `earnings_by_place` and `day_route`, #424), the five place tools (`where_is`, `nearest`, `distance`, `places_at` and `where_am_i`) and the three live readings (`hydrogen_at_this_burn`, `player_status` and `ship_status`, #425) are offered no more, and a call of one of their names is refused as no such tool. Their facts are views, columns and functions `query` reads (`docs/crew-member-query.md` "The Views", `docs/crew-member-query.md` "The Query"), each a measure, a match or a reading the code works out, never one the model composes:
  - the ledger's: `trip_fuel` (the usual leg to the target, with what would be left), `ship_months` (a ship's profit after its running costs, and hours flown), `routes` (a route's spread with its least count), and `open_runs` and `books` (the runs still open and what waits for a label), each written by `HistoryAdapter` or `NowAdapter` from the ledger's own measures;
  - the places': `place_named` matches a name by `PlaceIndex.Find`, `distance_km` measures from positions in a table no view reads, and the nearest is a query ordered by it; a place's description, with its sentences holding a digit left out, and the jurisdiction are columns of `places` and `now`;
  - the live readings': `player_now`, `ship_now` and `warnings_now`, rounded and banded by `ReadingQueries` as the state note is, with the hydrogen at this burn, the vitals leaving only in a query's result in the exchange that asked for them (DATA-23).
- **Each reads the store** (`docs/crew-member-store.md`'s opening): what a view adds is the code's measure, match or band, never a source of its own.
- **They left once the measure set answered through `query` as well as with them**, each question with what its answer must hold. **As well** means its questions right as often, the number check passed as often, and the first sentence no more than about half a second later; a measure the ledger keeps a least count for counts as not as well unless the answer keeps the count. #416's spike measured the design before it was accepted (`docs/crew-member-cost.md` "What One Read Tool Measured"), and #423 the app's views and functions once built (`docs/crew-member-views-measured.md` "What the Views Measured"): the measure set and the reads set answered as well, the commands within one miss in four runs since #427's lines in `game_action`'s description. The fixed tools' set and the reads set are gone, their lines in the measure set or dropped, so that it stays at 60 (`docs/voice-llm-models.md` "The Models").

## What Withholding Each Tool Measured

#397 ran `measure-llm` on Claude Haiku 5.5 with thinking off, over the fixed tools' set (`docs/voice-llm-models.md` "The Models"): two to four questions for each of the ledger's ten fixed tools, 30 in all, each with what its answer must hold from the made-up store. It ran the set once with every tool offered, then once for each tool withheld (`--withhold`), with only that tool's lines; a call of the tool withheld is refused as not offered. With every tool offered, an answer is right when it called its tool and passed the number check, since the tool's figures are the code's; with the tool withheld, when it also held what the line expects. With every tool offered, all 30 were right, and none was cut. The time is the median to the first sentence.

| Tool | Right, withheld | Number check passed, withheld | First sentence, every tool | First sentence, withheld | As well |
|---|---|---|---|---|---|
| `recent_runs` | 3 of 3 | 3 of 3 | 1,966 ms | 2,068 ms | yes |
| `running_costs` | 1 of 3 | 3 of 3 | 2,041 ms | 1,856 ms | no |
| `costs_by_stop` | 3 of 3 | 3 of 3 | 1,795 ms | 2,943 ms | no: time |
| `earnings_by_place` | 2 of 3 | 3 of 3 | 1,989 ms | 2,549 ms | no |
| `day_route` | 3 of 3 | 3 of 3 | 1,553 ms | 2,190 ms | no: time |
| `last_visit` | 1 of 3 | 3 of 3 | 1,417 ms | 2,607 ms | no |
| `ledger_status` | 0 of 2 | 2 of 2 | 1,423 ms | 2,420 ms | no |
| `usual_fuel` | 0 of 3 | 3 of 3 | 1,813 ms | 2,072 ms | no |
| `fuel_routes` | 1 of 3 | 2 of 3 | 1,815 ms | 3,094 ms | no |
| `earnings` | 2 of 4 | 3 of 4 | 1,585 ms | 1,958 ms | no |

Why each that stays does:

- **`running_costs`**: two of its three questions called `costs_by_stop`, not `query`, and gave the made-up ledger's figures, which differ from the store's; in the app its `total_paid` would be right, so these misses are partly the made-up data's. But the views hold no hours flown, so its cost per hour flown has no query.
- **`costs_by_stop`**: every answer right, but 1.1 s later, two of the three in three rounds.
- **`earnings_by_place`**: "where do I earn the most this month" called `earnings` twice and named no place; the others were right, 0.6 s later.
- **`day_route`**: every answer right, but 0.6 s later; and one query counted the legs with `spoiled IS NOT 1`, which keeps a spoiled leg too, right only because the question was a count (#414).
- **`last_visit`**: "when was I last at Green Glade Station" called three other tools and said the player had never been; "when was I last on Arial" read the day a run ended there, not an arrival. 1.2 s later.
- **`ledger_status`**: the views hold no open runs, kept-apart entries or labels (ADR 0027 left them out), so both questions were answered from `recent_runs` and `running_costs`, wrongly.
- **`usual_fuel`**: no answer worked the usual leg out from `now` and `legs`: each called `hydrogen_at_this_burn`, with `ship_status` or `fuel_routes` beside it, and none `query`.
- **`fuel_routes`**: "how much fuel does Miller's Rest to Everus Harbor take", two legs and so a least count, went to `where_is` and was cut; "which of my routes burns the most hydrogen" filtered on `spoiled = 0`, which drops every leg (#414), and took four rounds.
- **`earnings`**: the spread of three mining runs kept the least count (too few for a spread) but said "four" and was cut; "what did the Cutlass make after its running costs" left out the costs outside runs, as in the spike.

It is one run of two to four questions a tool, so a tool near the bar may change with another run. Withheld, a tool's questions often went to another fixed tool rather than `query`: 10 of the 14 misses never called `query`, and of the 20 lines that did, 16 were right. So it measures whether a tool can leave the others as they are, more than whether `query` answers its questions.

**With `query` as the ledger's only tool** (`--withhold all`), the place tools and the game's readings still offered, the same 30 lines ran twice, and 21 of 30 were right in each run. The first request fell to a median of 5,592 input tokens, from 8,957, and the first sentence came at a median of 2,149 ms, against 1,760 ms with every tool. By tool, over both runs:

| Tool | Right | First sentence, every tool | First sentence, `query` alone |
|---|---|---|---|
| `recent_runs` | 6 of 6 | 1,966 ms | 2,199 ms |
| `running_costs` | 6 of 6 | 2,041 ms | 1,766 ms |
| `costs_by_stop` | 6 of 6 | 1,795 ms | 2,026 ms |
| `day_route` | 6 of 6 | 1,553 ms | 2,086 ms |
| `fuel_routes` | 5 of 6 | 1,815 ms | 2,700 ms |
| `earnings` | 5 of 8 | 1,585 ms | 2,087 ms |
| `earnings_by_place` | 4 of 6 | 1,989 ms | 2,749 ms |
| `last_visit` | 4 of 6 | 1,417 ms | 1,889 ms |
| `usual_fuel` | 0 of 6 | 1,813 ms | 2,316 ms |
| `ledger_status` | 0 of 4 | 1,423 ms | 2,257 ms |

- **The 18 misses**: 4 are `ledger_status`'s, which no view can answer; 6 are `usual_fuel`'s, each sent to `hydrogen_at_this_burn` and never to `query`; 5 are answers whose figures were right but which the number check cut: a count equal to the query's `LIMIT` (#415), twice; a date said as an ordinal ("the fourth of December", "the 1st"), which the check allows only whole (#257), twice; and the least count's "four runs or more", a number of the rule and not of the result. One is "three weeks back", the model's own arithmetic, rightly cut. The last 2 are "what did the Cutlass make after its running costs", which summed the runs and left out the costs outside them in both runs.
- **So `query`'s figures were right** in 47 of the 50 answers to the other eight tools' questions; what it got wrong is the profit after running costs, a measure across two views, and one figure of its own.
- **What it doesn't keep**: "which of my routes burns the most hydrogen" ranked the routes once by `avg()` of a leg's share, not by the ledger's median, and the expects still passed; `running_costs`' cost per hour flown has no query, since no view holds hours flown, and the set doesn't ask it.
- **Against the bar**, with `query` alone: `recent_runs`, `running_costs` and `costs_by_stop` were right every time, passed the check and came within 0.3 s; `day_route` was right every time but 0.5 s later.

These runs led to `query` as the one tool that reads (`docs/voice-llm-views.md` "The Store's Query"): every read tool leaves together, once its views and functions answer the measure set as well ("The Fixed Tools").
