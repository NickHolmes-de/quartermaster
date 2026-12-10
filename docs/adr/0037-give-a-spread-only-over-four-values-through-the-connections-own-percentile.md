# Give a Spread Only Over Four Values, Through the Connection's Own Percentile

## Status

Folded into docs/ledger-measures.md "The Measures" and docs/crew-member-query.md "The Query", 2026-12-10.

## Context

ADR 0025's "the median and the quantiles are SQLite's own" point makes `percentile_cont()` SQLite's own, and leaves the ledger's least count for a spread (four runs) to the description: "the description says them". With `query` as the only tool that reads (ADR 0035), the description has not held it:

- **A spread over three runs**: "what's the spread of my mining runs per hour" gave the quartiles of the three mining runs, and missed the runs' own rates, in one of #429's runs (#432). Asked to count the rows first (#426), the model then said the least count back ("a spread needs at least four") in three of #431's four runs, which no result holds and the number check cut.
- **A spread rightly given, called "the middle half"**: the model says a route's quartiles as "the middle half of the legs" of its own accord. The number check cuts it at "half", a fraction no result holds. No wording stopped it: not naming the quartiles, nor asking for low and high, nor a phrase to copy (#276, #426). `fuel_routes` solved the same cut by giving the words in its result, `middle_half` (#322).

Evidence: #423's, #426's, #429's and #431's runs of `measure-llm --withhold reads`, and #432's eight (`docs/crew-member.md` "What the Views Measured"). The developer accepted it in #432's session.

This ADR supersedes ADR 0025's "the median and the quantiles are SQLite's own" point in part: in what it says of the quantiles, and of the least count for a spread being the description's alone.

## Decision

**The queries' connection registers its own `percentile_cont()` over SQLite's, which gives null under four values, and a result says a spread in words, so that a spread the books would not give can't be given, and a spread given can be said as the model says it.**

- **The app's `percentile_cont(x, p)`**: an aggregate written in C#, registered on the queries' connection under SQLite's name, so that SQLite's own is not reachable there. It interpolates as SQLite's and the ledger's quartiles do (`LedgerMeasures.Quantile`), and fails a query where SQLite's would. Over fewer than four values, the ledger's least count for a spread, it gives null. It is no window function.
- **`median()` stays SQLite's own**: a median is not a spread, and the usual leg's least count, three, is applied by the views (`routes`, `trip_fuel`).
- **A result with a quartile says it in words**: a result whose rows sent hold a value `percentile_cont` gave at 0.25 or 0.75, or `routes`' low or high, carries `middle_half`, "half of the rows lie between the quartiles", which the number check reads. "Half" then passes in the rest of that exchange, as with `fuel_routes`.
- **A spread over too few rows says so**: a result whose rows sent hold a null from a `percentile_cont` that had one to three values carries a fixed note, "too few rows for a spread: query each row and say each one", with no count in it, so that the model reads the rows and names no least count.
- **The description** names `percentile_cont` as null with too few rows, then each row said, without the count.

## Alternatives

- **Keep wording the description.** Not chosen: four wordings over #426's, #429's and #431's runs each left a cut, at "half" or at a least count, and the model calls a spread the middle half of its own accord.
- **Refuse `percentile_cont` in a query, and give a spread only through views.** Not chosen: a view gives a spread only by the groupings written for it, and the point of `query` is grouping by two things at once (ADR 0025).
- **A function of a new name, such as `quartile()`, beside SQLite's own.** Not chosen: the model writes `percentile_cont`, which would stay reachable with no least count.
- **Let the number check pass "half" in every answer.** Not chosen: "about half the tank" would pass where a tool gave 48%.
- **Make it a window function as well.** Not chosen: no query in the measure sets has used one, and SQLite's own error tells the model to write the query again.

## Consequences

- A spread over three runs can't be given through `query`, whatever the query; over #432's eight runs no answer was cut at "half" or at "four", and with the note the mining spread gave each run in all four runs that had it.
- The app keeps a second measure of its own beside `pooled_rate`, and a test holds it to SQLite's at several fractions, so that a figure through `query` stays the report's.
- "Half" passes in an exchange whose query gave a quartile, the cost `fuel_routes` already carries.
- A query that uses `percentile_cont` with `OVER` fails where SQLite's own would run.
