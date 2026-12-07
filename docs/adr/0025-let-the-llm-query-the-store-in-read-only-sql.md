# Let the LLM Query the Store in Read-Only SQL

## Status

Accepted, 2026-12-03. Its "an authorizer" point is superseded by 0032, its "One tool, `query`" point by 0035 in what it says of the fixed tools that stay, its "The result is a tool's result" point by 0036 in what it says of a computed column holding text, its "the median and the quantiles are SQLite's own" point by 0037 in what it says of the quantiles and the least count for a spread, its "The number check reads the result as it reads a tool's" point by 0038, which takes the check out of the app, and its "the app registers only the measures the ledger defines itself" point by 0042 in what it says of `pooled_rate(profit, hours)`.

## Context

The LLM's tools each answer one fixed question on one dimension, and can't be combined (`docs/crew-member.md` "Why it is designed afresh"). "What do bounties in the Cutlass earn per hour" (faction by ship) and "what do I still need for the power plant" (a recipe less what the player has) have no tool. A tool for every combination would never end. So the LLM has to write the question itself, while the code still computes every figure the app reports (`CLAUDE.md` "Ground Rules") and the number check still holds (CLOUD-10).

The questions in the scenarios are mostly filter, group and aggregate, over the five kinds of knowledge (`docs/crew-member.md` "The Five Kinds of Knowledge"). Whatever runs the LLM's question must be unable to write, loop for ever, reach a file or the network, or read a field the allow-list doesn't name (DATA-13), and it must build under NativeAOT with no reflection.

The task was #367. The engine is sqlite.org's pinned `sqlite3.dll` (ADR 0031, from #380), whose build was checked before it was chosen. That check showed three things this ADR now follows (#383): a column read through a view is named by its base table, `median()` and `percentile()` are SQLite's own, and the build has eponymous virtual tables.

## Decision

**The LLM asks the store through one tool, `query`, whose only input is one SQL `SELECT` statement, which the app runs with SQLite on a connection that can only read, within bounds of time and size, and whose result the code checks and rounds as it does every tool's.**

- **One tool, `query`**, with one parameter, `sql`: one statement, at most 2 KiB. Its description gives the views the query may read and their columns (ADR 0027), a few example queries, and the rules below. The fixed tools that stay keep their own (`docs/crew-member.md` "The Store and Its Queries").
- **SQLite runs it**, in the background app's process, as `whisper.cpp` runs (ADR 0013), loaded as the app starts, as voice is (ADR 0030).
- **Safe by construction**, each guard SQLite's own, so that no check of the query's text is relied on:
  - **one statement**: text left after the first statement is refused;
  - **an authorizer** (`sqlite3_set_authorizer`), consulted as the statement is prepared and before any row is read, allows only a `SELECT`, reads of the tables the views ADR 0027 names read and only inside those views, and a fixed list of functions. It refuses every write, `ATTACH`, `PRAGMA`, a change of the schema, a transaction, a read of `sqlite_schema`, and every virtual table the views don't read. The build's eponymous virtual tables are among them, which a query can name without creating them: `sqlite_dbpage`, `dbstat`, `bytecode`, `sqlite_stmt` and `carray` (ADR 0031), and the `pragma_` functions, `json_each` and `json_tree` of every build. `sqlite_dbpage` reads a database's raw pages past every view, and `pragma_table_info` names the columns no view holds;
  - **the connection** is opened read-only (`SQLITE_OPEN_READONLY`) on databases the app writes through a connection of its own (ADR 0026), with `query_only` on, defensive mode on (`SQLITE_DBCONFIG_DEFENSIVE`), extensions not loadable, the schema not trusted, and temporary storage in memory, so that a sort never spills the player's data into a temporary file;
  - **limits** (`sqlite3_limit`) on the statement's length, its columns and its expressions' depth, and **no compound select**: a limit of one select (`SQLITE_LIMIT_COMPOUND_SELECT`) refuses a `UNION`, an `EXCEPT` or a recursive query, since a compound's column has its left-most select's metadata, so that a value of a later select would pass under that column's kind (`SELECT profit_auec FROM runs UNION ALL SELECT 50000` would pass a figure the model wrote as one of the store's);
  - **a progress handler** that interrupts it after 250 ms, so that a large join can't run for long;
  - SQLite has no network access, and with `ATTACH` refused it reaches no file but the store's.
- **The result is a tool's result**: at most 20 rows and 8 KiB, with the count of all its rows (`LlmAllowList.BoundedUtf8`). The code rounds or cleans each value by its column's kind, as CLOUD-10 asks of every figure:
  - **a plain column**, one the query reads unchanged through a view, takes the kind of the table's column the view reads it from (ADR 0027). SQLite's column metadata names a view's plain column by its base table, never the view (ADR 0031), so the kind is keyed by the schema, table and column the metadata gives, whatever the query or the view calls it, so that a name is always cleaned as a name and a figure rounded in its own unit;
  - **a computed column**, an aggregate or an expression of the query's or of a view's, has no origin in the metadata. It is a figure whose unit its name's ending gives (`_auec`, `_hours`, `_per_hour`, `_share`, `_km`, `_scu`, `_count`); a text value in it, or a name with no known ending, gives an error result instead. So a view works out only figures, and text from the game leaves only through a plain column, cleaned.
- **The measures whose definition matters are functions, never the query's own arithmetic**:
  - **the median and the quantiles are SQLite's own** (its `ENABLE_PERCENTILE`, ADR 0031): `median()`, and `percentile_cont()`, whose fraction from 0 to 1 is the ledger's. They interpolate between the nearest two values as the ledger's quartiles do (`LedgerMeasures.Quantile`), so that over the same rows a figure given through `query` is the report's. `percentile()`, whose percentage from 0 to 100 a model could mistake for a fraction, and `percentile_disc()` are not allowed. The least counts the ledger keeps (four rows for a spread, three legs for a usual one) are not SQLite's: the description says them, the measure set looks for a spread over fewer rows, and the fixed tools that give them stay (`docs/crew-member.md` "The Fixed Tools"). A later pin of SQLite must keep `ENABLE_PERCENTILE`, or the app registers its own;
  - **the app registers only the measures the ledger defines itself**: `pooled_rate(profit, hours)`, written in C#, so that a group's rate is pooled as the ledger pools it, never an average of the runs' rates;
  - the authorizer's list of functions holds them, and the tool's description says to use them.
- **The number check reads the result as it reads a tool's**, with one addition: a value of a computed column that equals a number written in the query's own text is not allowed by it, so that `SELECT 50000 AS profit_auec` can't pass a figure the model worked out. The query's numbers, in strings too, are found by a small reader that skips its comments. A plain column's values come from the store, and are allowed whatever the query filtered on, so that a date selected and filtered on still passes. The row count is the code's own, and is allowed as before.
- **What the guards can't rule out**: the authorizer sees tables, columns and functions, not operators, so a query can still do arithmetic over literals alone (`SELECT 49999 + 1 AS profit_auec`), or choose a wrong measure (`avg` of a rate). The system prompt forbids both, the measure set looks for them (`measure-llm` names a query whose computed column has an operator over literals), and if real play shows either, the query's numbers are refused outside `LIMIT`, by a new ADR.
- **An error is a result**: a refused statement, one too slow, a column of no kind, or a syntax error gives a note from a fixed set, with SQLite's own message for a syntax error or an unknown name, which names only what the query wrote. The LLM may try again within CLOUD-5's four requests.
- **The ground rule reads**: the code computes every figure; the LLM may choose, in a query the code checks, which figures the code computes. A measure whose definition is subtle (a spread, a pooled rate, the fuel a leg usually takes) is a view's column, one of the functions above or a fixed tool, so that a query seldom needs more than to filter, group, count and sum. The guards don't enforce that; the prompt and the measure set hold it.
- **A query's result is text from the game**, as a fixed query's is, so that no game action is carried out after it in the exchange (GAME-16).

## Alternatives

- **JavaScript run in the app.** Not chosen: the questions don't need a general language, a script can do its own arithmetic outside the store, and loops need bounding. The .NET engines (Jint) rely on reflection, which NativeAOT rules out, and a native engine would need a sandbox of the app's making.
- **A query language of the app's own**, as JSON the LLM fills (filter, group and aggregate over named views), interpreted in C#. Not chosen: it needs no library, but the app would build and keep an interpreter, joins such as "need minus have" are hard to express in it, and the model has never seen it, where it writes SQL well.
- **More fixed tools**, one for each combination. Not chosen: it is how the app stands now, and the reason for the redesign.
- **DuckDB**, an analytical engine with medians and quantiles. Not chosen: a native library ten times SQLite's size, for a few thousand rows, and SQLite's build has a median and quantiles of its own (ADR 0031).
- **The data in the prompt**, for the LLM to work out the answer. Not chosen: it breaks the ground rule and sends far more of the player's data.

## Consequences

- A question that joins kinds, or groups the ledger by two dimensions, is answered without a tool written for it.
- SQLite is a native library to pin and check (DEV-13) and to publish beside the executable (ADR 0031).
- When accepted, `CLAUDE.md`'s ground rule is reworded as above, CLOUD-10 gains the rule on the query's own numbers, the threat model gains the threat of a query the LLM writes, and `docs/voice.md` gains the `query` tool.
- A wrong join, a wrong column, a wrong measure or arithmetic over literals gives a wrong figure that the check passes. The views, the app's functions, the examples and the measure set (`docs/voice.md` "The Models") bound it; it is not ruled out.
- The build of SQLite must have its column metadata (`SQLITE_ENABLE_COLUMN_METADATA`) and its percentiles (`SQLITE_ENABLE_PERCENTILE`), which ADR 0031 checked of 3.54.1 and checks again at each new pin.
- A refused query costs a round of the exchange's four.
- The tool's description grows the cached prefix, and a query takes more output tokens than a fixed tool's call (`docs/crew-member.md` "The Store and Its Queries", "The Cost and the Latency").
- Tests drive the guards: each refusal of the authorizer, the eponymous virtual tables among them, the limits, the progress handler, a plain column's kind taken from its base table through a view, a compound select refused, and the rule on the query's own numbers.
