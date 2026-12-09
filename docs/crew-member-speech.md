# How the Crew Member Speaks

The part of the crew member's design (`docs/crew-member.md`) on how Mags speaks: the tone from the situation, never listing what it can do, memory, unasked speech, their measure and the code they need.

How Mags sounds, so that the crew member feels a little more alive: a tone that fits the moment, no lists of what it can do, a memory of what the player told it and nothing else, and goals met said in a line. It builds on `docs/voice-llm.md` "The Crew Member", whose persona and guardrails hold: the answer first, one to three sentences, figures as the tools give them, never the fourth wall. The tone and the rule on lists are built (`docs/voice-llm-state-note.md` "The State Note", `docs/voice-llm.md` "The Crew Member"); what is still to build is in "What It Needs in Code".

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
