# Let a Name a Function Finds Leave a Query as a Name

## Status

Folded into docs/voice-llm-views.md "The Places' Views and Functions" and docs/crew-member-query.md "The Query", 2026-12-10.

## Context

The developer accepted ADR 0035 on 2026-12-04 with the changes #416's spike recommended (`docs/crew-member.md` "What One Read Tool Measured"). This ADR records the one change that alters an earlier decision. The other two are plan details: the description names the questions each view answers, and the views gain a place's description and the jurisdiction. `docs/crew-member.md` holds those.

ADR 0025's "The result is a tool's result" makes a computed column a figure: a text value in it gives an error, so that text from the game leaves only through a plain column, cleaned. ADR 0035 makes a place's name a function the code registers, `place_named`, which gives the charts' name of the place said. In the spike, "where is Miler's Rest" selected `place_named('Miler''s Rest')` as a column three times. Each try was refused as text, and the answer missed the place. A name the function gives is a name from the store, not text the query composed, so refusing it only costs a round.

## Decision

**A computed column whose value is the result of a function the code registers to give a name from the store leaves as a name, cleaned as a plain column of names is, and every other computed column stays a figure.**

- **Which functions**: each registered function says whether it gives a name. `place_named` does. A function that gives a figure, `distance_km` and `pooled_rate`, does not.
- **Only the function's own value**: a column is a name only when its whole expression is one call of such a function. Text that a query builds around it, by `||`, `printf()` or `CASE`, is still refused, so that the query can't compose text of its own.
- **Cleaned and checked as a name**: the value is cleaned as a `GameName` is. It is among the names the number check reads as given, never among its figures.
- **Supersedes** ADR 0025's "The result is a tool's result" in what it says of a computed column holding text.

## Alternatives

- **Keep the rule, and have the description show the function only in `WHERE`.** Not chosen: the model reached for the function as a column three times, in one line, despite the description's example in `WHERE`, and each refusal cost a round of the exchange's four.
- **A view of every name with what it matches**, joined in place of a function. Not chosen: a fuzzy match is not a join of stored rows, and a view of every misspelling can't be built.
- **Let any computed text leave, cleaned.** Not chosen: a query could then compose text, such as a figure written as words, that no table holds and the number check reads as a name.

## Consequences

- "Where is Miler's Rest" can be answered by `SELECT place_named(…) AS place`, in the round that asks it.
- The result's code must tell which computed columns are one call of such a function. SQLite's metadata gives a computed column no origin, so how it tells is the task's to design, with a test that a call wrapped in other text is refused.
- A function the code adds later says whether it gives a name, and a test checks each that does gives only the store's names.
