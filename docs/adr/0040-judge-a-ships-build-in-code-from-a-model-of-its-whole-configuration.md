# Judge a Ship's Build in Code, from a Model of Its Whole Configuration

## Status

Folded into docs/voice-llm-views.md "The Ship's Build", 2026-12-10.

## Context

A player asks "my Super Hornet is underpowered, what are my options" or "how can I improve my ship". Today the model answers from the universe's views (ADR 0025): it compares one component's stats with another's and names a better part. That answer is wrong in kind, for three reasons.

- **The parts depend on each other.** A larger power plant helps only where something draws the power it adds. A stronger shield draws more of it. Power and coolant raise the ship's signature. Since 4.0 the power is shared out in segments, so a ship can be worse after a part that is better on its own.
- **"Better" depends on what the ship is for.** Combat wants shields and staying power, stealth a low signature, hauling and long trips quantum speed and range.
- **The model knows little of the game's mechanics.** It already works out differences no result held, a figure of its own (#503, #513). Asked to judge a build, it would make up the rules it judges by. The ground rule that the code computes every figure the LLM is given holds for a judgement too.

What the data gives:

- **Given**: each ship's stock loadout and each component's stats, with a power plant's output, each part's draw and a cooler's coolant (`docs/universe-store.md` "Ships", "Items and Components").
- **Not given**:
  - what a port takes, which is in the ship's encrypted implementation file (ADR 0024, `docs/game-data.md` "The Stock Loadout"), so a port's size is known only as the size of its stock item;
  - how the game shares power and coolant out, which is the game's code, not its data;
  - heat, signatures, a gun's damage and a shield's resistances, which are not extracted (#376, `docs/universe-store.md` "What Is Not Known");
  - what the player has fitted, which only the player can say (ADR 0028).

## Decision

**A ship's build is judged in code, from a model of its whole configuration and a goal the player names, and the LLM only turns the player's words into a call of it and says its result as given.**

- **The model**: a ship's ports, each with its type, its size and the part in it. A port's size is its stock item's size, an assumption the result says it rests on, since what a port takes is not readable (ADR 0024). The parts are the stock loadout, with any part the player has said is fitted in its place (the notebook, ADR 0028).
- **The evaluation** gives a sheet of readings, each marked exact or approximate:
  - the power budget: output against each part's draw, in each power state;
  - the coolant budget: a cooler's output against what the parts need;
  - the shields' points and regeneration;
  - the quantum drive's speed, spool and range.
  
  Heat, signatures and weapons join the sheet once they are extracted. Until then, a goal that needs them is said as not known.
- **The suggestions**: for one goal, the code tries each legal swap: a part of the port's type and size. It keeps the builds whose power and coolant still balance, ranks them by the goal and gives each change with its effect, worked out by the code. Later, the swaps can be limited to what the player can get: a blueprint held, or a shop (ADR 0023).
- **The goals**, to begin with: power and coolant headroom, shields, and quantum range. Combat, stealth and mining follow as the data for them is extracted.
- **The game's rules**, how power and coolant are shared out, are written in the code by hand, each with the patch it was checked on and the observation it rests on. A community calculator may be read to find a rule but is never copied or taken as a source, so that each rule is checked in play.
- **The LLM's part**: a tool of the code's own, apart from `query` (ADR 0025), whose arguments are a ship, a goal and any limits the player sets. The tool's result is the sheet and the ranked changes as rows, said as given.
- **Until the model exists**, a request to improve a ship, or for a better part than one fitted, is declined as not something the crew member can judge yet. A comparison the player asks for between two named parts stays `query`'s.
- **"A Better Power Plant"** in `docs/crew-member.md` becomes the model's scenario: its "best choice" is the code's, for the goal "power".

## Alternatives

- **The model judges from the views' stats**, as now. Not chosen: it judges one part at a time, by rules it doesn't know, and works out figures of its own.
- **A view of the best part of each type and size.** Not chosen: "best" in isolation is the error this ADR corrects, since it ignores the budget and the goal.
- **Take a community calculator's rules and figures.** Not chosen: they are another project's work and may be wrong or out of date for the build the player plays. The game's data, from the player's own archive, stays the one source of figures (ADR 0023), and the rules are checked in play.
- **Wait for the game to show the readings.** Not chosen: the game shows almost none of them (`docs/crew-member.md` "Ship Stats"), which is why players look them up outside it.

## Consequences

- An answer on how to improve a ship rests on the whole build and the player's goal. It is the code's, so it can be tested.
- The rules for sharing power and coolant are hand-written and may change with a patch. 5.0, expected in December 2026, may change them. Each rule names the patch it was checked on, so that a stale rule can be found.
- A port whose stock item is smaller than the largest it takes hides a legal swap, and one whose stock item is larger than the smallest hides a smaller one. The result says that the sizes are the stock parts'.
- Combat and stealth goals wait on heat, signatures and weapons being extracted.
- Until the model exists, "how can I improve my ship" gets a decline, not a list of parts, so #513's difference doesn't arise there.
- The work is its own milestone, "Ship Builds", after The Notebook and Goals, since the player's fitted parts and goals are kept in the notebook.
