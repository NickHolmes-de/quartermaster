# Send with the Player's Words the Views That Hold Each Name They Said

## Status

Folded into docs/voice-llm.md "One Exchange", 2026-12-10.

## Context

The model reads the universe's data through `query`, with at most four requests in an exchange. A player names a part without saying what kind of part it is: "how much more power does the Tempest put out than the Fierell". The model can't tell whether the Tempest is a ship, a component or an item, so it guesses `ships`.

`docs/crew-member-query.md` "A name the player says is matched in SQL" settled how the model finds such a name:

- by `LIKE` on a view's name column;
- not by a function such as `item_named`, since a function still leaves the model to guess which view to filter;
- after a wrong guess, by the note of a result with no row (#493), which names the views that hold the name.

The note answers the wrong guess, but only after the guess has used a request. #504 measured the cost. In 3 of 11 runs of the universe's set, the comparison above gave no figure:

- Twice it read `ships`, then `components` (and once `items`). The fourth request, with `tool_choice` `none`, could only promise the difference.
- Once it read `ships` alone and said no ship holds either name, without following the note.

Where the first query went to `components`, the answer was right in every run. The code already knows which view holds each name: `ships`' `name`, `components`' `component` and `items`' `item` are in the universe's database on the PC. A call the model must remember to make, whether a tool or a function, costs a request or a guess.

## Decision

**Before the first request, the code looks up the player's words in the universe's names, and sends after them one line naming each name it found, the views that hold it and, for a component or an item, its type, with no figure.**

- **The line**: `Names the books hold: "Tempest" is a PowerPlant in components; "Fierell" is a PowerPlant in components.` It is set apart from the player's words, never inline, so that the model reads it as the code's and never speaks it as the player's. A name in more than one view names each view, as #493's note does.
- **What it holds**: the name as the view holds it, cleaned as a `GameName` is, the view, and the type as the view's `type` column has it. It holds no size, grade or other figure, so that it gives the model no number the result did not hold, and a name that holds a digit is sent as its view holds it, like any name in a result.
- **How a name is matched**: case ignored, as whole words, against each name of the three views and against each word of a name. A word that matches more than four names gives nothing, so that "Anvil" or "Shield" adds no line. At most four names are sent, so that a sentence of common words can't fill the request.
- **The source**: the universe's database the queries' connection reads, through a lookup of the code's own, not a query of the model's, so that it costs no request and no part of a query's 250 ms.
- **#493's note stays**, for a name the line misses, such as one the speech recogniser spelt otherwise.
- **The allow-list** gains a row for the line, sent with the first request: the game's own names, views and types, never the player's data.
- **The choice of view stays the model's**: the line says where a name is, and the model still writes the query.

## Alternatives

- **A tool that says what a name is.** Not chosen: each lookup costs a request out of the four, which is what #504 ran out of, and the model would have to know when to call it.
- **A function, such as `item_named`.** Not chosen, for the reason "A name the player says is matched in SQL" gives: the model still has to guess which view to filter with it.
- **Mark each name up inline**, as `Tempest [component: power plant]`. Not chosen: the model may repeat the bracket in an answer, and the text-to-speech would speak it.
- **More requests in an exchange.** Not chosen: it pays for each wrong guess in time before the first sentence, rather than avoid the guess.
- **A fuzzy match**, as `place_named` makes for a place. Not chosen for now: a place has many forms (a code, a short name), while a ship's, a component's or an item's display name holds the word a player says, and the speech recogniser's prompt spells the game's names (ADR 0013). A fuzzy match can be added if a measure set shows names the recogniser spells otherwise.

## Consequences

- A question that names a component or an item goes to the right view on its first query, which leaves room within four requests for the query of a comparison. `measure-llm` over the universe's set measures it, against #504's 3 misses in 11 runs.
- A name that is also an ordinary word, such as the ships "Arrow" or "Nomad", adds a line to a question that never meant it. The line only says where a name is, so the cost is some tokens and, at worst, a query the model needn't have made.
- The first request grows by a line where a name is found, and by nothing otherwise.
- The code keeps the names of the three views at hand, read from the universe's database and read again when it is written, as the places' functions keep the positions.
- `docs/crew-member-query.md` "A name the player says is matched in SQL" and `docs/voice-llm-allow-list.md` "The Allow-List" change with the task that builds it, #511.
