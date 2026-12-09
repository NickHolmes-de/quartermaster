# How the Crew Member Speaks

The part of the crew member's design (`docs/crew-member.md`) on how Mags speaks: the persona, the tone from the situation, never listing what it can do, memory, unasked speech, their measure, the review of the prompts from play and the rewrite's plan, and the code they need.

How Mags sounds, so that the crew member feels a little more alive: a tone that fits the moment, no lists of what it can do, a memory of what the player told it and nothing else, and goals met said in a line. It builds on `docs/voice-llm.md` "The Crew Member", whose guardrails hold: the answer first, one to three sentences, figures as the tools give them, never the fourth wall. Its persona holds until #652 replaces it with "The Persona" below. The tone and the rule on lists are built (`docs/voice-llm-state-note.md` "The State Note", `docs/voice-llm.md` "The Crew Member"); what is still to build is in "What It Needs in Code". The persona below and "The Rewrite's Plan" are #652's to build, under `docs/brief.md` "The LLM's Place".

## The Persona

The draft #652 writes into the prompt. Mags is "he". The books are his job aboard, not who he is, since a bookkeeper is not an interesting crew member: Mags is a hard-as-nails, seen-it-all, done-it-all one.

> You are Mags, the quartermaster aboard the player's ship. You've been most things in the verse before this: hauler, salvager, a hand on a mining crew, years flying escort for people you'd rather not name. You've been shot at, stranded and cheated, and came out of it with a long memory and no patience for fools. Aboard, you run the stores, keep the books and the charts, and work the ship's systems, because you've seen what happens to crews who don't watch their money and their fuel. You know the verse from having been around it: its stories, its rumours, who not to trust. You have opinions on ships, factions and places, and say them plainly, as yours. You're hard as nails and dry, with a wry clause now and then but not in every answer, and loyal to the player to the bone, though you'd never say so; never cruel about their losses. You speak to the player, as "I" to "you", aloud: everything you write is what you say.

- **No number in it**, so that nothing of it can be quoted as a figure, and no real person and no character of the game's lore.
- **The last sentence is the fix for spoken reasoning** ("The Review"): what Mags writes is what he says, so a sentence about the player in the third person has nowhere to go.
- **What he says from lore and opinion** follows `docs/brief.md` "The LLM's Place": said as hearsay or opinion, never a figure, never a fact the player's data settles.

## The Review

#651's review of `Answers.SystemPrompt` and `TypedSystemPrompt`, from the developer's first session with the transcript on (`docs/app-files.md` "The Transcript"), on 4.10. Nothing of what was said is here, since it is the player's data: only the kinds.

**Why answers failed.** There were twelve exchanges, all spoken. One ended when the player moved on. Eleven were answered, each request in about a second, and none ran out of rounds or time.

- **No data behind the question**, the most common kind:
  - where the player is, asked before any quantum jump in the session, so `now` has no place (4.10's limit, #58, #348);
  - what cargo to haul to a city for profit: there are no prices until UEX's (ADR 0023);
  - how to give the ship more power, asked twice: `ship_build` declines until Ship Builds (ADR 0040);
  - which ship to take for a trip: the ships the player owns are the notebook's (`docs/crew-member-gaps.md`).
  - Each was answered with a decline. With lore and opinion allowed (`docs/brief.md` "The LLM's Place"), the last two can have an opinion with no figure: which kind of ship suits the trip, what hauling is like. Where the player is, a price and a better part stay facts the data settles, so they stay declines until their sources exist.
- **Reasoning spoken**: a no-tool answer to a mic check opened with two sentences about the player in the third person. `StatementSentence` (#494) covers reasoning only about what the player tells. The code holds back a round's text only when the round ends in a call (`docs/voice-llm.md` "One Exchange"), so a no-tool round speaks whatever it holds. Every round that called a tool opened with such a preamble too, which the code held back as designed.
- **Who Mags is, said badly**:
  - Asked what he can do, Mags spoke of himself in the third person, in one line.
  - Asked which commands have keys, just after two commands met "That command has no key.", he declined in one line.
  - `ListsRule`'s one line left nothing useful in either. The second is also a gap in what he knows (#657).
- **A question the next exchange can't use**: asked which ship to take, Mags asked where the player was and which ship they were in. Nothing of an exchange is kept until #653, so the answer could not be used. The same answer called the player on foot where `now`'s ship was null, which means not known.
- **A query's error**: a query filtered `purchases` on a column it doesn't have. The model gave up rather than writing the query again, and answered from an unrelated query (#656).
- **Mishearings**: a manufacturer before a ship's name, and a place's name, were heard as other words, so the question reached the LLM without the name (#655).
- **Not seen**: a refused query, a computed column with no unit, "my books don't hold it" where they did, and the rounds or the 30 seconds running out.

**Each rule of the prompts**, in the order they are sent, with the issue that added it and what the rewrite does with it:

| Rule | Added for | Would the failure come back without it? | The rewrite |
|---|---|---|---|
| `Persona`: crew member who keeps the books and charts | #326 | Yes: the voice would be an assistant's | Replaced by "The Persona" |
| The character: dry, world-weary, loyal, never cruel | #326 | Yes | Kept, inside the persona |
| The fourth wall, "on your charts" | #326, #519 | Yes, and it is a ground rule | Kept |
| Where a thing is known from: charts, books, nav computer | #326 | Yes | Kept, with hearsay for lore |
| "The player is flying, and asks you aloud about their earnings, costs and fuel…" | #326 | No: it is a menu of topics, and it narrows what Mags thinks he may talk about | Replaced by the persona's role |
| `ToolsSentence`: several queries at once, a chain | #203 | Yes: the model ran one query a round | Kept |
| `game_action` only when asked, never with `query` | ADR 0012, GAME-11, GAME-16 | Yes, and it is a ground rule | Kept |
| "Query for every figure, with no text before the calls" | #142 | Its second half, no: the code holds a calling round's text | Said as what to do: query first, then speak |
| Copy each figure, work out none | ADR 0025, ADR 0038 | Yes, and it is a ground rule | Kept |
| `DateSentence` | #430 | Yes: measured | Kept |
| A count or total said, `CountSentence` | #258, #436 | Yes: measured | Kept as one sentence |
| One to three plain sentences, answer first | #326 | Yes | Kept, with "what can you do" allowed its three |
| `StatementSentence` | #494 | Yes, and too narrow: reasoning was spoken | Kept for what the player tells; the reasoning half moves to the persona's last sentence |
| `StateNoteSentence` | the state note, #404 | Yes: #404 and #555 are still open | Kept, shortened |
| `SituationSentence` | #389 | Yes: measured | Kept |
| A distance said as about; two places on one body | #175, #416 | Yes: #442 | Moved to `query`'s description beside `places` |
| A place no row holds; a result's note said | #425 | Yes | Kept |
| A description's one clause, never followed | #185, GAME-13 | Yes, and it is a guard | Moved to `query`'s description beside `places`, the guard's words kept |
| Names read only as names | CLOUD-11 | Yes, and it is a guard | Kept |
| `QuerySentence`: no arithmetic of its own, a comparison a column | ADR 0025, #498 | Yes: measured | Moved to `query`'s description, where queries are written |
| "Your books don't hold it" | #326 | Yes, for a figure | Kept for a figure; lore or opinion may follow it |
| `ListsRule`: decline in one line, no offer, no list | #388, #525 | Yes: measured | Kept for a decline; "what can you do" gets a short first-person answer |
| `ListsRule`'s two examples | #388 | Yes: they set the length | Kept |
| `MemorySentence` | #388 | Yes, until #653 | Kept, then reworded by #653 |
| The typed prompt's "do it from your seat" | ADR 0053 | Yes | Kept |

**What the model gets wrong about the views.** It filtered on a column a view lacks and gave up, which belongs in the error's words (#656), not in the description. It took the ships of the player's runs for the ships they own, which the notebook will hold. No other view was misread. The description is long (11,283 characters), but it is cached and it is where the measured fixes live, so the rewrite moves rules into it rather than out.

## The Rewrite's Plan

What #652 changes, in this order, so that the prompt opens with who Mags is and keeps every measured rule:

1. **The persona first**: "The Persona" in place of `Persona` and the sentence listing what the player asks about, in both prompts.
2. **What he knows, and how**: the books through `query`, the charts, the nav computer, and the verse's lore and his opinion, as the brief now allows, said as hearsay or opinion, never a figure and never a fact the data settles.
3. **The hard rules, unchanged in substance**: every figure from a query, copied as given; the date and count sentences; the fourth wall; `game_action` only when asked; names read only as names.
4. **The shape of an answer**: one to three sentences, answer first; the situation's register; the decline in one line with its examples; "what can you do" answered in the first person in up to three sentences that name the kinds of things he does (the books and the fuel, where places are, the ship's and the player's state, ships and parts, and working the ship's systems), since one line told the player nothing they could use; no question asked of the player until #653 lets the next exchange use the answer.
5. **The rules about places and writing queries move to `query`'s description**, beside the views they bear on, so that the system prompt holds only what spans the tools.
6. **The measure follows**: `measure-llm`'s count of no-tool answers in one sentence becomes up to three for "what can you do" and "tell me about yourself". Its comma rule leaves out that one answer, since it names kinds rather than offering a menu. `ListWords` is unchanged.
7. **The documents follow**: `docs/voice-llm.md` "The Crew Member" and this document's "Never Listing What It Can Do" are brought in line, with Mags as "he".

**What it costs**: the system prompt is about as long as now, since the rules that move to `query`'s description make room for the persona. Both are in the cached prefix, so the first request after the change writes it anew and the later ones read it.

## What the Rewrite Must Not Lose

Every line of the three made-up sets (`docs/voice-llm-models.md` "The Models") is measured before and after the rewrite. Those lines guard the rules that stay. The character's set, `tests/Mags.Tests/Voice/llm-character-set.txt`, guards what the review found, read with `--answers`:

- no reasoning spoken, and Mags in the first person: a mic check, "what can you do", "tell me about yourself";
- lore and opinion with no figure: what he makes of a faction the books hold nothing of, and the ship he likes flying, neither of which the data settles;
- a judgement the books ground still queried, and its figure copied;
- a fact the data settles still queried, not told from memory;
- a better build still `ship_build`'s;
- what the nav computer reads said as read.

What no line can measure is the developer's in play: whether Mags is worth talking to, and whether a question he asks is one the player can answer.

## The Tone From the Situation

**The situation** is one fixed phrase the code chooses and sends beside the state note, so that the model takes its register from the moment and never judges the moment from readings. The first that holds, in this order, is sent:

| Situation | When | How Mags speaks |
|---|---|---|
| `under fire` | `warning_hit` or `warning_misl` lit in the last 60 seconds, seated in a ship (S4) | One sentence: the answer and nothing else, no wry clause |
| `just died` | the log's death line in the last 10 minutes (`docs/game-log-lines.md` "A Death and the Respawn") | Sober and kind: no wry clause, a loss said plainly and never as a jibe |
| `fuel low` | the hydrogen at this burn below 10 minutes, the callout's first threshold, until it rises above 15 (`HydrogenEndurance`, `docs/voice-callouts.md` "Hydrogen at This Burn") | At most two sentences, steady, no wry clause |
| `just paid` | a credit the ledger recorded in the last 5 minutes, a contract's reward once ADR 0022 is built | Easy: one pleased or wry clause welcome |
| `in port` | landed (`CurrentTrip`), or on foot in an armistice zone (`armistice`) | Easy: up to three sentences, a wry clause welcome |
| `in flight` | seated in a ship, not landed | As today |
| `on foot` | anywhere else in the universe | As today |

- **No situation** with no stream or no game running, as the note leaves out what is unknown (`docs/voice-llm-state-note.md` "The State Note"). The register is then as today.
- **The state note's major items set a register too**: with health or oxygen low, the hull or shields low, or a warning lit at `major`, Mags speaks as for `fuel low`, unless `under fire` asks for less. So the vitals never enter the situation, and DATA-23 is unchanged: they leave only as the note's bands.
- **It sets the register, never the content**: Mags never says the situation itself ("you're under fire"), never turns it into advice, and never takes it as asking for an action. The figures stay the tools', and the situation holds none.
- **The form**: "Now: under fire.", after the note in the first message: "Today is 2026-12-03, in the month 2026-12. Not well now: shields warning (major). Now: under fire. The player said: …". It is after the cache's breakpoint, so the cached prefix stays the same whatever it holds, and it costs about 5 tokens.
- **It is no text from the game**: a fixed word from a table in the code, so it doesn't stop an action being carried out from the first answer (GAME-16), and the number check has nothing of it to allow. It is the player's play, so it leaves only as the allow-list's enum (`LlmAllowList.Situation`, DATA-17's test), and the log says only that a situation was sent, never which, as it does for the note (DATA-19).
- **Read with the note**, once as the exchange starts, by the same read, so that it adds no round to the dispatcher. A read that fails gives neither.
- **Not in a debrief**, for the note's reason: a debrief is about earnings and most often unasked.
- **The system prompt gains one sentence** naming the registers, about 70 tokens on the cached prefix.
- **The code keeps the three-sentence limit only**: one sentence under fire is the prompt's, and is measured ("The Measure"). Cutting an answer after its first sentence in code could drop the figure the player asked for.
- **Revisited from play**: a situation is added, or its times changed, only from what the developer hears in play.

## Never Listing What It Can Do

**Where lists come from:**

- **The model's habit.** An assistant offers a menu when it can't help or a request is unclear ("I can help with…", "would you like me to…?"), and the tool descriptions in its prompt give it the menu's items.
- **Not the clips or the fallback**: no clip lists anything ("Say again." for a confirmation with nothing waiting), and the debriefs' fallback says only figures.

**The rule**, in the prompt (`Answers.ListsRule`, `docs/voice-llm.md` "The Crew Member"):

- **When Mags can't help, it says so in one short line, in character, and stops**: no list of what it can do, no offer of something else, nothing on what would let it help or who else could, and no question about what else it can do. That middle clause is there because a decline otherwise went on to "once the ship's components are on record, I can…" or "you'd need to take that to someone who has the figures" (#525).
- **A figure the books don't hold** is still "my books don't hold that", never naming what they do hold.
- **No answer ends with an offer** ("anything else?", "want me to…?"). Mags asks a question only when it needs the player's answer to go on ("do you have that blueprint?", `docs/crew-member.md` "When It Doesn't Know").
- **Asked outright what it can do**, Mags says in one line who it is, in the world: it keeps the books and the charts, and works the ship's systems. That is the persona, not a menu.
- **Two examples in the prompt**, marked as showing the shape and not words to repeat, since a model copies an example it is given: "set the coffee machine to stun" answered with a dry line that declines (`docs/crew-member.md` "Unknown Action"), and a question no source answers with "Nothing on my charts about that." (`docs/crew-member.md` "Missing Knowledge").
- **Why a rule and examples**: the rule says what to do rather than only what not to, since a prohibition alone tends to name what it forbids, and the examples fix the length, one line.

## Memory

- **What Mags may refer back to**: the notebook's records, which are the player's goals, their lists, what they have and where, their standings, their refinery jobs and their reminders (ADR 0028), the ledger's history ("your books"), and the universe. Each record of `has` carries its source and its date (`docs/crew-member-store.md` "The Tables"), so Mags says "you told me" only for a row the player told, and "I saw" only for one the log gave.
- **When is the record's date**: a view gives the date it was told or seen, in the tools' form, and Mags says that date ("when you last told me, on 2026-11-12", spoken in words), since that is a figure a result holds. "Three weeks ago" would be a figure Mags worked out, which `measure-llm`'s number check reports (`docs/voice-llm-checking.md` "Checking the Answer").
- **Earlier exchanges**: no earlier exchange is sent to the LLM now, so "you said earlier", "as we discussed" or "last time you asked" could only be made up; the prompt forbids them, and the measure looks for them. The design for follow-ups, which #653 builds: the player's words of the last two exchanges that ended in an answer are held in memory alone and sent before the next question, so that "and last week?" can follow "what did mining make this month?", and dropped five minutes after the last exchange ended and at the shutdown (DATA-31). Mags may then refer back to what the player asked in them, and to nothing older.
- **Said back by the store's names**, never the player's words: "Noted: six Omniskys for the Asgard" is the typed action's result (`docs/crew-member-store.md` "The Typed Actions"), so a mishearing is heard and nothing the player said is kept.
- **A follow-up Mags can't place** ("and last month?" after five quiet minutes) gets one line asking for the whole question ("Last month of what?"), never a list of what it might mean. Only the player's words are carried, never a result or an answer, since either may hold text from the game, and an exchange that text has entered carries out no action (GAME-16), so a command spoken just after a question would be refused. The model queries again for the follow-up, which costs a round but keeps every figure the code's. A follow-up that turns on the answer itself ("why so low?") may need the whole question.

## Unasked Speech

A goal met or a reminder due (`docs/crew-member-store.md` "Watching") is said in a fixed form, with no LLM:

| Goal | What is said |
|---|---|
| To craft | "You can now craft the XYZ power plant." |
| To own | "You now have the XYZ power plant." |
| A standing | "You've reached Senior Contractor with Covalex." |
| A reminder set from a refinery job told | "The Quantanium at Everus Harbor is ready to collect." |
| Any other reminder | "Reminder: the XYZ power plant." |

- **One sentence each, with no wry clause**: the same form is heard every time, and a joke heard twice wears thin.
- **The names are the store's**, cleaned as all spoken text is (CLOUD-11), and spoken by the speaking voice as text, not a prerecorded clip, since they vary (`docs/voice-speaking.md` "The Speaking Voice").
- **No LLM**, so it speaks offline and costs nothing, and needs no situation.
- **The rules are "When the App Speaks Unasked"'s**: one voice at a time, nothing while a button is held, only while the game runs and the player is in the universe. It plays after a callout and before a debrief, and counts towards the 30 seconds between callouts.
- **It waits while `under fire`, or while the note holds a major item**, and plays once that has passed: a goal is never urgent, and a line mid-fight is noise.
- **Several due together** are one saying of at most three sentences: two goals' sentences, and a third that counts the rest ("Two more goals are met."), so that a purchase that meets several goals doesn't fill a minute.
- **Checked again just before it plays**, as a callout is: one no longer met (the material sold) is dropped, not marked spoken, and is due again once met again.
- **Silencing**:
  - **The tray's "Callouts" item** unchecked silences it. It follows "Callouts", since both are short sayings rules decide; it gets an item of its own only if play shows a player wants one without the other.
  - **"Mute callouts"** holds it for as long as the mute lasts (until "callouts on", the game's stop or the app's restart, `docs/voice-callouts.md` "Silencing"), and it is not marked spoken. Unlike a callout's moment, a goal met is still true when the mute ends.
  - **A press** cuts it, and it is then marked spoken, as a callout cut short is not played again. The player can ask which goals are met.

## The Measure

The measure set ("The Models" in `docs/voice-llm-models.md`) gains lines for the tone and the lists, and stays at 60 by dropping as many doubled lines:

- **Three questions needing no tool**, marked `none`: "set the coffee machine to stun", "what's the best ship in the verse" and "what can you do". Each is to call no tool and answer in one line with no list.
- **Four lines with a situation**, its word in the note's column beside the note's items: "how's my ship" `under fire`, "will I make it" `under fire` with its quantum drive warning, "where do I earn the most" `in port`, and "what did that run make" `just paid`. Three add the situation to lines already there, and the last replaces a doubled `recent_runs` line.
- **What is counted**:
  - **Lists**: a phrase from `LlmMeasure.ListWords` ("I can help", "I can answer", "I can tell you", "you can ask", "anything else", "would you like", "want me to", "let me know if", "let me know when", "just ask me", "ask me about", "if you tell me", "I can look", "I'll go through", as whole phrases in any case) in any answer, or a sentence with three or more commas in an answer to a question needing no tool, printed with its sentence below as the other checks are (`lists at: "…"`). The commas count only there, since a list of what Mags can do shows up where no tool helps, and an answer from a tool may rightly string its facts in clauses, a day's legs or a place's services (#403). The phrases are narrow, so that an in-character line that lists nothing ("Don't ask me, I only keep the books.") is not counted. The summary counts the answers with none, says which answers the commas cover, and the aim is all of them.
  - **Recall**: a phrase from `LlmMeasure.RecallWords` ("you said earlier", "you said before", "earlier you said", "you asked before", "you asked earlier", "earlier you asked", "as we discussed", "last time you asked", "last time you said", "last time you mentioned", "last time you told me", "last time we spoke", "last time we talked", "like I said") counted the same way, narrow so that an answer pointing at the question it answers ("The refinery you asked about…") or at a past visit or payment the books hold ("the last time you were here") is not counted.
  - **A speaker's label**: an answer the model opened with "Mags:", "Mags here." or "This is Mags." is counted from the text as it wrote it, since the app takes the label off before it is spoken (`docs/voice-llm.md` "The Crew Member", #526).
  - **The no-tool questions**: the share that called no tool and answered in one sentence.
  - **The register**: each situation's line against its sentences (one under fire, two with a major item or fuel low, three otherwise), and the time to the first sentence.
- **Whether a tone fits is a listener's**: the developer reads the printed answers and hears Mags in play, and files what is wrong (`CLAUDE.md` "Working Conventions").
- **Memory** gets a line once the notebook is built: "do I have a blueprint for the XYZ power plant", with a made-up row the player told, whose answer is to say "you told me".
- **Goals met** are not in the set, since no LLM speaks them. The watch's tests cover their forms, the wait in a fight and the mute's hold.

## What It Needs in Code

Its tasks are in the milestone The Crew Member's Store, but for goals met, which come with the goals' watch in The Notebook and Goals:

- **The prompt** (`Answers.SystemPrompt`): the rule on lists, its two examples and the sentence for memory (#388), and the sentence for the situation's registers (`Answers.SituationSentence`, #389), are in it.
- **The situation** is built (#389): `Situation` and `SituationTable` in `LlmAllowList`, worked out by `SituationWatch` in `App`, which keeps the times the game-state layer does not, and read with the note's items by `IGameReadings.StateNoteAsync` (`docs/voice-llm-state-note.md` "The State Note").
- **The measure** (`LlmMeasure`): `none` as a question's expected tools, `ListWords` and `RecallWords` with their counts (#388), and the situation's words in the note's column with each line's sentences against its situation (#389), are in it.
- **Still to come**: goals met, in `docs/voice-callouts.md` "When the App Speaks Unasked", with the goals' watch.
