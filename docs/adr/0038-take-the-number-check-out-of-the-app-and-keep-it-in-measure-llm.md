# Take the Number Check Out of the App and Keep It in measure-llm

## Status

Folded into docs/voice-llm-checking.md "Checking the Answer", 2026-12-10.

## Context

The number check (CLOUD-10) reads each sentence of an answer or a debrief before it is spoken, and ends the answer at the first sentence with a number no query of the exchange returned. ADR 0025 kept it for `query`'s results and added the rule on the query's own numbers. The developer decided in the session of 2026-12-06 to take it out of the app and keep it in `measure-llm`, after this count of what it has cost.

- **About 30 issues exist because of it**: 17 bugs, 6 questions, 6 tasks and a limitation, 6 of them still open (#343, #496, #499, #503, #505 among them).
- **Of the 17 bugs, 11 cut a right answer**: "half" (#322, #426, #432), a month the made-up ledger fixed (#331), a count under `LIMIT` (#415), a least count said back (#429), a day of the month (#430), two counts joined by "and" (#438), "second" as a unit of time (#490, #505), and a digit in a ship's name said in part (#499). Each was mended by a new rule in the check or a new field in a result, and the rule in `docs/voice-llm-checking.md` "Checking the Answer" is now one paragraph of about 1,500 words.
- **3 were holes** the check let through: a figure's sign (#253), number words (#254) and a `LIMIT` setting the row count (#417). Closing them is what made it read words, ordinals, fractions and multiples, where most false alarms come from.
- **3 caught a figure the model worked out**: rows it counted (#436), "7 more" (#498) and "7 segments" (#503). That is what the check is for, and it caught it three times against eleven right answers cut.

What makes the figures right is mostly not the check: the code computes every figure a result holds, rounds it as it is to be spoken (ADR 0025), and the system prompt asks for each to be copied as given.

## Decision

**The background app speaks an answer and a debrief without the number check, and `measure-llm` keeps the check as a measurement: it reports each sentence it would have cut, and cuts nothing.**

- **In the app**: no sentence is checked before it is spoken, no answer is cut for a number, and the "couldn't check" clip (`couldnt_check`) is no longer played for it. A debrief is spoken as the LLM wrote it, not replaced by its template for a number. The log's line for a cut, with its `FigureKind`, goes with it.
- **In `measure-llm`**: `NumberCheck`, `QueryNumbers` and the result's allowed numbers stay, so that each run reports, per answer, the sentences with a number no result holds, the number and its kind (`CheckCut`), as it does now. The answer is scored whole, not ended there. A rise in that count after a change of prompt, model or view is the sign to look at.
- **What still keeps the figures right**: the code computes and rounds every figure it gives the LLM (ADR 0025's result, the views, `pooled_rate`, `percentile_cont`), and the system prompt asks for each figure copied as given and for none worked out. Neither is a check.
- **The ground rule** in `CLAUDE.md` reads: the code computes every figure it gives the LLM; the LLM may choose, in a query the code checks, which figures the code computes, and is asked to say each as given. It no longer says that every figure the app says is one it worked out, since nothing now stops the model saying another.
- **CLOUD-10** is withdrawn as a requirement of the app. Its rule on a query's own numbers stays in `measure-llm`'s check, so that a measure still tells a figure the query wrote from one the store gave.
- This supersedes ADR 0025's "The number check reads the result as it reads a tool's" point, in that the app no longer runs the check.

## Alternatives

- **Keep the check strict**, mending each false alarm at its source. Not chosen: eleven right answers cut against three catches, with a new rule for each, and the next false alarm is as likely as the last.
- **Check only figures in digits and dates in the tools' form.** Not chosen by the developer. It would have ended most false alarms, since the words, ordinals and fractions caused them, but the check would still cut right answers, as #499's ship name shows, and still cost a rule for each.
- **Drop only the failing sentence and go on** (#343). Not chosen: it keeps every false alarm, and only makes each cost less.

## Consequences

- No answer is cut for a number, and the player no longer hears the clip mid-answer.
- A figure the model works out, rounds, misreads or recalls from its training is spoken as it wrote it, and the player can't tell it from a right one. The measure set is the only place that shows it.
- A figure's sign is no longer checked. So a reading whose sign matters, such as fuel that would run dry, should say it in words the code chose, not as a negative figure the model must read; the task that takes the check out looks at the fuel readings for this.
- Threat T38 ("the answer spoken misleads the player") loses CLOUD-10 as a mitigation, and T50 the rule on a query's own numbers. Both are scored again, and `docs/security/requirements-met.md` loses CLOUD-10's line.
- #343, #496 and #505 are no longer needed, and #499 only in `measure-llm`. #503 stays, as an answer's quality, not the check's.
- The code that remains for `measure-llm` alone (`NumberCheck`, `QueryNumbers`, the allowed numbers `StoreQueryTool` gathers) stays tested as it is, so that the measurement stays right.
- `docs/voice-llm-checking.md` "Checking the Answer", `docs/voice-debriefs.md`, the security documents and the crew-member documents that cite the check are brought in line by that task.
