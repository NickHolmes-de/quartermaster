# Check Each Column a Query Reads, and Allow a Row Count Over a View

## Status

Folded into docs/crew-member-query.md "The Query", 2026-12-10.

## Context

ADR 0025 has the LLM's queries guarded by SQLite's authorizer, which allows "reads of the tables the views ADR 0027 names read and only inside those views". The spike of #391 built that authorizer over a made-up store and found two cases the point doesn't cover (`docs/crew-member.md` "What the Spike Measured"):

- **`count(*)` over a view.** SQLite flattens the view and asks the authorizer for a read of no column of its base table, with no view named. Under ADR 0025 as written, that is a read outside a view, and is refused. Yet the model writes `count(*)` in most runs.
- **A common table expression named as a view.** SQLite names a CTE as the innermost view of the reads inside it, just as it names a view. So `WITH runs AS (SELECT * FROM history.payments) SELECT … FROM runs` passes a check of the view's name alone, and reads every column of a base table. The spike's code review found it.

The developer accepted ADR 0025, with this ADR superseding its authorizer point (#406).

## Decision

**The authorizer allows a read of a table's column only inside one of the views, and only of a column the views read; and it allows a read of no column only of a table the views read, which gives its row count and nothing else.**

- **A read of a view's own column**, which SQLite asks for as a read of the temporary view, is allowed for the views ADR 0027 names.
- **A read of a table's column** is allowed only where SQLite names one of the views as the innermost view of the access, and the column is one of the columns the views read. That list is the one that gives each column's kind (ADR 0027). So a CTE named as a view reads nothing the views don't already show.
- **A read of no column**, which `count(*)` over a view makes, is allowed only of a table the views read. A query can then count that table's rows, named directly too, but can read none of its values.
- **The rest of ADR 0025's authorizer stands**: only a `SELECT`, a fixed list of functions, and every write, `ATTACH`, `PRAGMA`, change of the schema, transaction, read of `sqlite_schema` and virtual table not read by a view refused, the build's eponymous ones among them.
- **DATA-17's test** (ADR 0027) adds a CTE named as each view and `count(*)` of a table no view reads to its hostile queries.

## Alternatives

- **ADR 0025's point as written**, refusing every read of no column. Not chosen: `count(*)` over a view would be refused, though it reads no value, and the model writes it in most runs, at a round of the exchange's four each time.
- **Refuse a query that holds `WITH`**, by its text. Not chosen: ADR 0025 relies on no check of the query's text, and a check of the text is easily fooled. The column check closes the case whatever the query's form.
- **Allow a read of no column only within a view's flattening.** Not chosen: SQLite gives the authorizer no way to tell it from a query that names the table, so the guard would rest on something SQLite doesn't say.

## Consequences

- `count(*)` over a view runs, and a CTE can read only what the views show.
- A table the views read can have its rows counted, so a view that leaves some of its table's rows out doesn't hide how many there are. A view that is to hide rows reads a table of its own.
- A column added to a view is added to the list of columns with its kind (ADR 0027), or the authorizer refuses it.
- The guards' task (#392) builds both cases, from the spike's `QueryConnection`.
