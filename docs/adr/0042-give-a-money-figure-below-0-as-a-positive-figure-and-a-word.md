# Give a Money Figure Below 0 as a Positive Figure and a Word

## Status

Folded into docs/crew-member-query.md "The Views", 2026-12-10.

## Context

A run's loss reaches the LLM as a negative figure for it to read (#522): `runs`' `profit_auec` and `rate_per_hour`, and `ship_months`' `profit_auec` and `profit_after_running_costs_auec`, are below 0 for a loss. Nothing checks an answer's figures in the app (ADR 0038), so "a profit of 3,400" can be spoken for a loss of 3,400. The fuel readings were given a word of the code's in place of a sign (#507, `docs/voice-llm-readings.md` "A Reading Whose Sign Matters"), since the model reads a word it is given more reliably than it keeps a sign it must copy. A reputation a contract takes away (`contracts`' `gives_reputation`) is the same kind of figure.

A positive figure alone breaks what is done over several rows: a sum of the profits, or `pooled_rate(profit, hours)`, would add a loss as a profit. ADR 0025's Decision registers only the measures the ledger defines itself, naming `pooled_rate(profit, hours)`. Giving the aggregates the word too changes that point, so this ADR is proposed in its place, from #536's design.

## Decision

**Each money figure a view gives that can be below 0 is given as a positive figure with a word beside it, worked out by the code from the unrounded figure, and the aggregates over a profit take the figure and its word.**

- **The words**: `profit`, `loss`, or `even` at exactly 0, in a plain column the adapter writes beside the figure, since a word a view worked out would be a computed text column, which `query` refuses.
  - `runs`: `profit_auec` and `rate_per_hour` with `outcome`, one word for both, since a rate has its profit's sign.
  - `ship_months`: `profit_auec` with `outcome`, and `profit_after_running_costs_auec` with `outcome_after_running_costs`.
  - `contracts`: `gives_reputation` with `reputation_outcome`, `gain`, `loss` or `none`, null where the amount is calculated.
- **The aggregates**: `pooled_rate(profit_auec, outcome, hours)` gives the pooled rate as a positive figure; `net_auec(profit_auec, outcome)` gives the net profit as one; `net_outcome(profit_auec, outcome)` gives the word for both. Each is written in C# and registered as `pooled_rate` is, as innocuous.
- **`query`'s description** asks for these over a profit, never `sum` or `avg`, and for the word to be said with each figure.
- **Unchanged**: running costs, what is spent and kept apart, a claim's fee and a price are positive already; the ledger and the console report keep their signs, since only the code reads them.
- This supersedes ADR 0025's `pooled_rate(profit, hours)` in its "the app registers only the measures the ledger defines itself" point: the measures registered are `pooled_rate`, `net_auec` and `net_outcome`, each taking the figure and its word.

## Alternatives

- **Keep the sign and ask the model to say "loss" for a figure below 0**: the rule #507 left for fuel, because a sign the model must copy is what it drops.
- **A signed column beside the positive one**, for sums and rates: the model could speak either, and the signed one is the one it would get wrong.
- **Positive figures with no aggregates of the code's**: a `sum` over mixed outcomes adds a loss as a profit, a wrong figure with nothing to show it.

## Consequences

- A loss is said as a loss from the word, not from a sign the model must keep.
- A `sum(profit_auec)` the model writes anyway is still wrong over mixed outcomes, and nothing refuses it: the description steers it, and `measure-llm`'s questions over a run that lost money (#543) measure it.
- The views and the queries that read `profit_auec` change: the measure set's expected answers follow, and `pooled_rate`'s two-argument form goes.
