# Show a Running Cost's Amount, Rounded, in Its View

## Status

Folded into docs/crew-member-query.md "The Views", 2026-12-10.

## Context

The developer decided this in #410, in the session of #395.

ADR 0027 says what is never in a view, among it "an entry's time or amount". The `running_costs` view built in #395 shows each running cost's amount (`amount_auec`), one row a payment. A running cost is an entry of the ledger, so the view can be read as breaking that point.

A question about costs needs the payments' amounts: "what did I spend on fuel at Lorville", "my biggest repair bill", a median payment. A view can't let a query sum or rank a column it doesn't let it read.

The fixed tools already send what such an amount gives away. `costs_by_stop` sends a stop's median payment and its total, which with one payment is that payment. A run with one contract has a profit close to its reward. So "an entry's amount" has in practice meant the raw entries and the balance, never a rounded figure of the ledger's measures.

This ADR supersedes ADR 0027's "Never in a view" point in what it says of an entry's amount.

## Decision

**A running cost's amount is in the `running_costs` view, one row a payment, and leaves only rounded to three significant figures, as every aUEC figure does; "an entry's amount" that no view shows means the entries table and the balance.**

- **The entries table is in no view**, nor is the balance, so that the ledger's raw changes of the balance and its running total never leave.
- **A running cost's amount** leaves through `running_costs` as a figure: rounded by its column's kind in a query's result (ADR 0025, ADR 0027), never as the ledger keeps it.
- **The rest of ADR 0027's "Never in a view" stands**: an entry's time, a session's name, start and end, a contract's ID and title, the zones, the seat and role, the game's channel and build, what DATA-4 keeps out, the killer of the player's ship, a voice channel, the player's words, and the vitals and the crime stat.

## Alternatives

- **The costs summed by ship, stop, kind and day.** Not chosen: a day with one payment still gives that payment away, a median payment becomes a median of days, and the view does work the query can do.
- **No amount in the view.** Not chosen: `query` could only count payments, and every question about what was spent would need a fixed tool, against ADR 0025's aim.

## Consequences

- Every question about running costs is a filter and an aggregate over `running_costs`, with what the fixed tools already send as the bound on what leaves.
- A single payment's amount reaches the LLM rounded, as it already can through `costs_by_stop`.
- `docs/voice.md` "The Allow-List" says what "an entry's amount" means in its list of what is never sent.
