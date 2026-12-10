# Make the Allow-List the Schema the LLM's Queries See

## Status

Accepted, 2026-12-03. Three of its points are superseded in part by ADRs since folded, and a document governs each: its "The authorizer" and "DATA-17's test" points by 0032 in what they say of a read of no column and of a common table expression (`docs/crew-member-query.md` "The Query"), and its "Never in a view" point by 0034 in what it says of an entry's amount (`docs/crew-member-query.md` "The Views") and by 0035 in what it says of the vitals and the crime stat (`docs/voice-llm-views.md` "The Store's Query").

## Context

What may leave the PC for the LLM is the fields an allow-list names in one place in the code (DATA-13). Today that place is the records of `LlmAllowList`: the JSON context that writes the requests knows only them, so a field not in them has no way into a request, and DATA-17's test proves it with marker values (`docs/voice.md` "The Allow-List").

Every parameter of a tool is an enum, a period, a small count or a place's name matched in code, so that no parameter is free text (`docs/voice.md` "The Ledger's Queries as Tools"). A query the LLM writes (ADR 0025) is free text by nature, and the store holds more than the allow-list names: the player's balance, an entry's time, the vitals, the seat. So the query must be unable to read a field the list doesn't name, however it is written.

The vitals are health data, and leave only in a result of `player_status` or the state note (DATA-23).

The task was #367. This ADR waits on ADR 0025. SQLite's build was checked for ADR 0031, and this ADR follows what that showed (#383): a column read through a view is named by its base table, and the build has eponymous virtual tables.

## Decision

**The LLM's queries can read only a set of views whose columns are the allow-list's fields, enforced by SQLite's authorizer as the query is prepared, so that a field the list doesn't name can't be asked for however the query is written. The views, with the kind of each table's column they read, are the allow-list's one place in the code for queries.**

- **The views** are defined in the code beside `LlmAllowList`, as SQL text in constants, over the store's five schemas (ADR 0026). They are mostly joined already, so that a common question needs no join: a run with its activity, ship, faction, profit, hours and local date, for one.
- **The authorizer** (ADR 0025) allows a read of a table's column only inside one of these views, and only of a table they read. A query that names a table of the store, `sqlite_schema` or a virtual table is refused before it runs. The build's eponymous virtual tables, which a query can name without creating them, are refused with them: `sqlite_dbpage`, `dbstat`, `bytecode`, `sqlite_stmt` and `carray` (ADR 0031), and the `pragma_` functions, `json_each` and `json_tree` of every build, so that no query reads the raw pages under the views or the names of the columns they leave out. A new pin of SQLite lists them again.
- **Never in a view**: the balance, an entry's time or amount, a session's name or its start and end, a contract's ID or title, the zones, the seat and the role, the game's channel and build, what DATA-4 keeps out of the ledger, the killer of the player's ship, a voice channel, the player's words, and the vitals and the crime stat, which leave only as DATA-23 and `player_status` allow.
- **Every table's column a view reads has a kind**: a name (cleaned and cut as a `GameName` is), a key, a fixed word, a date, or a figure with its unit. The kind decides how the value is cleaned and rounded in a result (ADR 0025), and the number check takes the names out first, as it does today. It is kept with the table's column, not the view's, since SQLite's column metadata names a view's plain column by its base table (ADR 0031).
- **A view works out only figures**: a column it computes is a figure whose unit its name's ending gives, as a query's computed column is (ADR 0025). A name, a key, a fixed word or a date is always a table's column, written by its adapter (ADR 0026), so that every text a view gives has its kind. A run's local date is one, and a stop's name is another: the store of places' name where it knows the place, else the raw name, chosen by the adapter and not by a view's `coalesce`.
- **What the player told the crew member** (ADR 0028) is allowed in the views as the player's own data: they told it so that it would be used.
- **"No parameter is free text" becomes "no query reaches a value the views don't hold."** The query is text, but SQLite's parser and the authorizer check it before it runs, and a text in it can only filter what the views hold. The typed actions' parameters keep the old rule: an enum, a bounded number, or a name matched in code against the store and turned into a key, as the place tools match a place (`docs/crew-member.md` "The Typed Actions").
- **DATA-17's test** fills every table of the store with marker values in every column no view holds, reads every view whole, runs a set of hostile queries (a table named, `sqlite_schema`, each of the build's eponymous virtual tables, by name and as a table-valued function, and with `count(*)`, which reads no column, a compound select, `PRAGMA`, `ATTACH`, a write), and fails if a marker reaches a result or a hostile query runs.
- **A column is added to a view** only with its row in `docs/voice.md` "The Allow-List", as a field of a record is today.

## Alternatives

- **Check the query's text for names it may not use.** Not chosen: a pattern over SQL is easily fooled by an alias, a quoted name or a subquery.
- **Filter the result's columns after the query has run.** Not chosen: the value has already been read, and an expression can carry it in another column (`substr(...)`), so the filter can't know where a value came from.
- **A second database holding only the allowed data**, copied from the store. Not chosen: it would work, but it copies every row to hold what views over the same tables give.

## Consequences

- The allow-list stays in one place in the code, and DATA-13 holds as it is written.
- When accepted, `docs/voice.md` "The Allow-List" gains the views and their columns, "The Ledger's Queries as Tools" its rule on free text, and `docs/security/player-data.md` DATA-17 its test of the views.
- The vitals keep their one way out, `player_status`, so that DATA-23 is unchanged.
- A question that needs a field no view holds is answered as not known, until a commit adds the column with its row in the table.
