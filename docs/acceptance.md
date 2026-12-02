# Phase 2's In-Game Checks

The script for #156: every check of its list that needs the running game, a microphone or a listener, in an order that can be played through in one sitting. Print it, tick each box, and note what failed beside its step.

- **Each check is marked** `log` when the app's log can prove it, or `yours` when only the developer can judge it (a sound heard, a figure against the report, the voice chat). Where `log` names the line, the check needs that line and the developer's ear both: the log shows it happened, the developer that it sounded right.
- **`pwsh scripts/check-acceptance.ps1`** reads the app's log, `%LOCALAPPDATA%\Quartermaster\quartermaster.log`, and the previous run's, `quartermaster.1.log`, and prints each `log` check by its step's number as evidenced or not, with no line of the log itself, so that its output can be pasted into the session (DEV-8). It exits 0 when every `log` check is evidenced, 1 when one is not, and 2 when there is no log. `-Path` reads other copies of the log instead, in the order given.
- **The log keeps only this run and the one before**, so run the script, and keep its output, at the end of each part, before the app is started a second time.
- **The issue numbers** in brackets are the tasks that added each check to #156's list.

## Part 1: Setup, With the Game Closed

1. **Publish.** Quit the app if it runs. Run `pwsh scripts/publish.ps1`; it exits 0. Run every command below with the published `artifacts\publish\Quartermaster.exe`. ☐
2. **Set voice up** [#161] `yours`: move `ggml-base.en.bin` and `kokoro\` out of the app's folder. Start the app, and choose the tray's "Set up voice": `quartermaster setup` lists both downloads with their sizes and hosts, asks once, and fetches all five files. Say no to its offers, and quit the app. Run `quartermaster setup` again: it fetches nothing. Delete the files moved out. ☐
3. **Make the clips** [#141] `yours`: `quartermaster voice clips` makes every clip; a second run makes none. ☐
4. **Test the speaking voice** [#141] `yours`: `quartermaster voice test-speech` plays "Say again.", then speaks the made-up answer with its figures in words, and "aUEC", "Everus Harbor" and "Lorville" spoken as words, not spelled out or dropped. ☐
5. **Pick the buttons**: `quartermaster voice pick private`, then the shared one it offers. ☐
6. **Check the mute key** [#153] `yours`: `quartermaster voice mute-key` says whether F13 is free in the game. With F13 bound to an action in the game, it names the action and offers F14, which is kept after Enter. Set the game's binding back after. ☐
7. **Teach Discord the mute key** [#153] `yours`: in Discord's settings, "Keybinds", add the action "Push to Mute". Run `quartermaster voice mute-key --send` first, since Discord would record the Enter that runs it, and then click "Record Keybind" within its 5 seconds: Discord records the key; `quartermaster voice mute-key --test` then shows Discord's mute icon for 5 seconds. ☐
8. **Set the key** [#140] `yours`: `quartermaster key set anthropic` takes a pasted key without showing it, and `quartermaster key status` says it is set. ☐
9. **Measure the LLM** [#158] `yours`: `quartermaster voice measure-llm --set tests/Quartermaster.Tests/Voice/llm-measure-set.txt` runs; its summary line goes into `docs/voice.md` "The Models". ☐
10. **The misread actions and the where_is chain** [#317] `yours`: in that run's lines, say whether "pop a flare and drop some chaff" now gives `launch_decoys` and `deploy_noise`, "gear in, then vertical thrusters on" gives `retract_landing_gear`, "when was I last at the nearest refinery" calls `nearest` then `last_visit` (#275), and "how far is the place I earn most from here" calls `earnings_by_place` then `distance` with no `from` (#323). Note each in `docs/voice.md` "The Models", replacing its "not yet measured" line. ☐

## Part 2: With the Game Running

Start the app, switch voice on from the tray, start the game, and sit as the pilot of a ship at a stop. A few runs, and a route flown three times or more, should already be in the ledger. Once seated, start `pwsh scripts/measure.ps1 -Minutes 60 -WithVoice` in a terminal, for step 39.

In a second terminal, start the recording for step 44 (#353): `quartermaster telemetry-watch --record <new capture file> <game folder>` (`docs/telemetry.md` "Recording a Session"). Its start is the notes' zero, and from then on eat and drink nothing, so that step 44's hunger and thirst warnings come. If the recording reads no frames while the app runs, the stream takes one reader only: stop it with Ctrl+C, leave step 44 out, and record #353's session on its own after this run.

11. **The model loads** [#138] `log`: the log says voice switched on and the speech model loaded. ☐
12. **Two presses** [#137] `log`: a private press and a shared press, each with a command, each capture a clip; the log gives the time from the press to the first sample. ☐
13. **The chat hears nothing** [#137] `yours`: with a listener in the voice chat, a private press is not heard (the mute key holds the chat muted). ☐
14. **Fixed phrases** [#138] `log`: a handful of fixed phrases are each recognised as their command, and several in one breath ("gear down and lights on") as each of them. ☐
15. **The release to the command** [#146] `log`: a spoken command logs a release-to-command time near `quartermaster voice measure`'s (about 0.2 s). The script prints the median. ☐
16. **Nothing said, and a near miss** [#138] `log`: a press with nothing said is dropped as no speech; a near miss ("gear dune") is not taken as a fixed phrase. ☐
17. **A command acts** [#139] `log`: a spoken command acts in the game, once, and the tone plays. Seeing it happen once is `yours`. ☐
18. **Not focused** [#139, #141] `log`: a command given while another window has the focus is not sent, and "The game needs the focus." plays. ☐
19. **Eject** [#139] `log`: "eject", then "confirm", ejects; "eject" left for 10 s is cancelled; "eject", then "cancel", does nothing. ☐
20. **The confirmation's time from the question's end** [#318] `log`: say "eject" and leave it: "Eject? Say confirm." plays, and "Cancelled." follows 10 s after that clip ends, not after you stopped speaking. That it is 10 s from the clip's end is `yours`: count from the clip's last word. ☐
21. **Four at once** [#139] `log`: four commands in one utterance carry out the first three, and "Only the first three." plays. ☐
22. **A press stops speech** [#141] `log`: a push-to-talk press while a clip or an answer plays stops it at once. ☐
23. **The LLM's command** [#143] `log`: "put the wheels down" puts the landing gear down, and the tone plays. ☐
24. **The LLM's destructive command** [#143] `log`: "eject me from the ship" chooses eject and asks "Eject? Say confirm."; nothing happens until "confirm". Say "cancel". ☐
25. **A question and a command** [#143] `log`: "how much did I make, and turn the lights on" answers the question, plays "Say the command on its own.", and leaves the lights as they were. ☐
26. **Will I make it** [#158] `log`: seated as pilot at a stop flown from before, with a quantum target set to a stop of a route flown three times or more, "will I make it" is answered with the median and what would be left, as `quartermaster report`'s fuel between stops has them. The figures are `yours`. ☐
27. **The usual fuel** [#158] `yours`: "how much fuel does the run to <a stop> usually take" names the route and its share of the tank, as the report has it; on foot, "will I make it" says there is no ship seated. ☐
28. **Fuel for the trip** [#159] `log`: setting a quantum target to such a stop plays "Not enough hydrogen for this trip." when the tank holds less than the route's median leg, "Hydrogen is tight for this trip." when it holds less than its worst only, and nothing otherwise. ☐
29. **Not twice** [#159] `yours`: setting the same target again within 10 minutes plays nothing; after a refill it plays again. ☐
30. **Hydrogen at this burn** [#144] `log`: flying as pilot with low hydrogen and a steady burn, "Hydrogen for ten minutes at this burn." plays once the reading drops below ten minutes. That it does not play again until a refill, a landing or a rise well above it is `yours`. ☐
31. **Boost** [#144] `yours`: a few seconds of boost that dip below a threshold and come back play nothing. ☐
32. **Mute callouts** [#144] `log`: "mute callouts" silences them and plays "Callouts muted."; "callouts on" ends it. ☐
33. **The run's debrief** [#145] `log`: two minutes after a contract's reward, a run's debrief of at most two sentences is spoken. Its figures against `quartermaster report`, and no debrief for a later earning of the same run, are `yours`, and so is that it is spoken in Mags's voice, as the answers are [#326]. ☐
34. **A callout in a debrief** [#145] `log`: a callout due during a debrief plays between two of its sentences, and the debrief goes on. ☐
35. **The session's debrief** [#145] `log`: leaving to the menu after a session with a closed run gives a session's debrief of at most four sentences. That a crash gives none is `yours`. ☐
36. **The mute key bound** [#153] `log`: with the mute key bound to an action in the game, a private press opens no microphone; the tray's voice line naming `quartermaster voice mute-key` is `yours`. Set the game's binding back after. ☐
37. **The callouts' item** [#144] `log`: the tray's "Callouts" item switches the callouts off. Quit the app and start it again: the item is still unchecked and the log says the callouts are off. Switch them on again. ☐
38. **Phrases without a key** [#162] `yours`: `quartermaster voice check` says it reads your bindings, and lists the fixed phrases whose action you have not bound, each with the category and name the game's Options, Keybindings shows. Bind one there, and run it again: that phrase is gone from the list. ☐
39. **The memory while recording** [#166] `yours`: once the hour is up, `measure.ps1`'s line says the memory is flat and gives the collections an hour; keep the line for `docs/app.md` "Measuring". ☐
40. **Where a place is** [#175] `log`: after a quantum jump to a station or a city, "where is Shepherd's Rest" names it, what it is on and its system, and its distance from where you are, said as "about". The distance against the starmap's is `yours`. ☐
41. **The nearest repair** [#175] `log`: still there, "where's the nearest repair" names up to three places with Vehicle Services, the closest first. That the first named does repair, refuel and rearm a ship at its pad is `yours`: fly there and look (`docs/locations.md` "What Is Kept"). ☐
42. **How long at this burn** [#184] `log`: flying as pilot with a steady burn for a minute or more, "how long can I fly at this burn" gives a time and the share in the tank; landed, it says you are landed. That the time is near the hydrogen callouts' is `yours`. ☐
43. **Where am I** [#188] `log`: after a quantum jump to a station or a city, "where am I" names it as where your last jump arrived, with what it is on, and the jurisdiction you are in; on foot in the session's first minutes, before any jump, it says where you are is not known, and still names the jurisdiction. That the jurisdiction matches the game's notice is `yours`. That it is said in Mags's voice, with no mention of the game, the app or a patch, is `yours` [#326]. ☐
44. **The vitals to the game's warnings** [#353] `yours`: with the recording running, and as far as play allows, take the vitals to the game's warnings. Eat and drink nothing until the HUD warns of hunger and of thirst. Spend time in EVA or an unbreathable place until the suit warns of oxygen. Take damage until the HUD warns of health, without dying if you can, since step 45 dies anyway. Stand on a hot and a cold surface until the HUD warns of body temperature. Note, by rough time since the recording began, when each warning first showed and what it said, and when each calm stretch (seated, as in step 39's hour, and on foot) and each hard stretch (sprinting, a fight or high G) began and ended. No clock times are needed, and nothing personal. A warning that never showed is noted as such. ☐
45. **A respawn** [#320] `log`: with the gear down, die in play and respawn: the log notes "Game.log shows a death", then "Game.log shows a respawn". That the tray's ship signals then show as unknown is `yours`. ☐
46. **Run the script**: `pwsh scripts/check-acceptance.ps1`, and keep its output. ☐

## Part 3: With the Game Closed

Quit the game; leave the app running with voice on.

The recording ends with the game's stop. Copy the game's `Game.log` out of the channel's folder now, before Part 4 starts the game again, and summarise it with the capture into a new file in your folder of recorded sessions, outside the repo (`docs/telemetry.md` "Recording a Session"). Keep step 44's notes beside it, and name both by file name only in a comment on #353.

47. **No game** [#139] `log`: a command is refused with "The game isn't running.". ☐
48. **The load idle** [#146] `yours`: with the app idle, `pwsh scripts/measure.ps1 -Minutes 5 -WithVoice` gives its working set with both models loaded (about 720 MB, ADR 0017) and a CPU under 0.5 % of one core. ☐
49. **This month** [#142] `log`: "what did I make this month" is answered aloud in one to three sentences. The figures against `quartermaster report` are `yours`. ☐
50. **The last run** [#142] `log`: "what was my last run" names its activity, ship and profit. The figures against the report are `yours`. ☐
51. **What the log keeps** [#142] `log`: the log names the tools called and each request's time and tokens. That it holds nothing of the question or the answer is `yours`: read the log. ☐
52. **Debriefs asked for** [#145] `log`: "debrief" and "debrief session" each give one. ☐
53. **Offline** [#142, #145] `log`: with the network off, a question gets "No answer came.", and "debrief" gives the plainer fallback. Switch the network on again. ☐
54. **No key** [#140, #142] `log`: `quartermaster key remove anthropic`, then switch voice off and on: the tray's voice line says answers are off, and a question gets "No key for answers.". Set the key again with `quartermaster key set anthropic`. ☐
55. **No speaking voice** [#141] `log`: move `kokoro\` out of the app's folder, switch voice off and on: the tray's voice line says "no speaking voice", and the clips still play (say "eject", then "cancel"). Move `kokoro\` back, and switch voice off and on. ☐
56. **Voice off** [#144, #146] `yours`: ask a question, then switch voice off and run `pwsh scripts/measure.ps1`: it meets the CPU target, and misses the working set only by what #163 names. ☐
57. **The store of places** [#174] `yours`: with voice on, move `places\LIVE.json` out of the app's folder: the tray shows "Places: not built yet" on a line of its own, and its menu offers "Update places". Do step 58 now, then choose it: a terminal runs `quartermaster places update`, and once it has written the store the note and the menu item go. After the next patch, at the game's first start, the tray shows "Places: update after the patch" until the update has run. Delete the store moved out. ☐
58. **No place data** [#175] `yours`: still with the store moved out, "where is Lorville" is answered that there is no place data. ☐
59. **The distance between two places** [#182] `log`: with the store back, "how far is Orbituary from Shepherd's Rest" names both and says they are both at Bloom, with no distance; "how far is Lorville from Orison" gives a distance said as "about". ☐
60. **The nearest to a named place** [#182] `log`: "where's the nearest refinery to Port Tressler" names up to three places with a refinery, the closest to Port Tressler first, near the starmap's. ☐
61. **The last visit** [#183] `log`: "when was I last at <a place you have jumped to>" gives the date and the days since, and the ship. The date against your memory or `quartermaster report`'s legs is `yours`. ☐
62. **A place's description** [#185] `log`: run `quartermaster places update` once with this version, so that the store is of format 2 (before it, the tray says "Places: update needed"). Then "tell me about Lorville" adds at most one clause of the game's own text about it, with no figure from that text. That the clause sounds right is `yours`, and so is that the answer is in Mags's voice, with the description as her charts' and no mention of the game, the app or a patch [#326]. ☐
63. **The nearest of a kind** [#186] `log`: "what's the nearest station to Lorville" names up to three stations, the closest to Lorville first, and no outpost or city. That they are stations on the starmap is `yours`. ☐
64. **The nearest with several services** [#186] `log`: "where can I find a hangar and a clinic near Lorville" names only places that offer both, or says Lorville offers them itself. That each named has both on the starmap is `yours`. ☐
65. **What is on or around a body** [#187] `log`: "which stations orbit Hurston" names the stations under Hurston, Everus Harbor among them; "outposts on Daymar with a freight elevator" names only outposts offering cargo, each on Daymar. That the lists match the starmap is `yours`. ☐
66. **Where the player paid** [#189] `log`: "where did I pay the most for repairs" names stops with a figure said as your own past payments, not today's prices, and says when some costs have no kind yet. The figures against `quartermaster report`'s running costs are `yours`. ☐
67. **Where the player earned most** [#190] `log`: "where do I earn the most" names stops with their profit and rate, and "which planet do I earn most on" names planets or moons. The figures against `quartermaster report`'s earnings are `yours`. ☐
68. **Today's route** [#191] `log`: "where have I been today" names the day's legs in order, each with its stops and the hydrogen used, and no time of day; a day you did not fly says so. The legs against `quartermaster report`'s are `yours`. ☐
69. **A place to narrow by** [#260] `log`: "how much did I spend at Lorville" names only Lorville's payments, "what do I earn at Hurston" only stops on or around Hurston, and "how much hydrogen does Everus Harbor to Lorville take" only that route and its return; each says which place it took. A name that is no place ("how much did I spend at Zzyzx") says there is no such place. The figures against `quartermaster report` are `yours`. ☐
70. **A question cancelled** [#280] `log`: ask "where have I been today", and before the answer comes press again and say "cancel": you hear "Cancelled." and no answer. ☐
71. **An answer cut short says nothing more** [#319] `log`: ask "where have I been today" on a day with several legs, and while its answer is being spoken, press and say "cancel": the sentence playing stops, "Cancelled." plays, and nothing more of the answer follows, also when the answer came whole [#321]. ☐
72. **A controller's button** [#302] `yours`: pick a controller button as the private button (`quartermaster voice pick private`, which names the button pressed) and switch voice off and on. A press of it captures a clip and its release ends it, moving the stick meanwhile changes nothing, and a key pressed while it is held is not taken. Pick the key back after. ☐
73. **Playback without a gap** [#303] `yours`: a clip ("gear down" with another window focused, which plays "The game needs the focus."), a callout and a session's debrief ("debrief session") each play through without a gap, a click or a cut-off end; a push-to-talk press during the debrief still stops it at once. ☐

74. **The ships' and minerals' names spoken** [#336] `yours`: `quartermaster voice test-speech --text "<names>"` with each of these three lines: "Aopoa, Banu Souli, Greycat, Kruger, Musashi, Vanduul, Esperia, Gatac, Mirai, RSI."; "Heartseeker, Starlifter, Yellowjacket, Tiburon, Pitbull, Medivac, Ursa, Hornet Mk II, MPUV."; "Quantainium, Lindinium, Janalite, Riccite, Stileron, Savrilium, Aslarite, Hadanite.". Each name is said as a word, not spelled out, and none sounds wrong; "Mk II" is "mark two", and "RSI" and "MPUV" are their letters. Note any that sounds wrong: it is fixed in `src/Quartermaster.Voice/Speaking/game-lexicon.txt`. ☐
75. **The places' names spoken** [#337] `yours`: `quartermaster voice test-speech --text "<names>"` with each of these three lines: "Levski, Orbituary, Ruptura, Rat's Nest, Vatra, Monox, Fuego, Ignis, Lyria, Wala."; "Shepherd's Rest, Humboldt Mines, Bud's Growery, Brentworth Care Center, Nuiqsut Emergency Shelter, Kareah, Jumptown."; "PYR1 L1, HUR L2, Farro Data Center III, MT DataCenter, Castra Jump Point, Tohil, Keeger Belt.". Each name is said as a word, not spelled out, and none sounds wrong; "PYR" is "Pyro" and "III" is "three". Note any that sounds wrong: it is fixed in the same file. ☐

## Part 4: A Game in Another Language

Leave the app running. This part comes last, so that its run of the game is the last one the app's log counts.

76. **Zones in another language** [#320] `log`: set the game to a language other than English, start it, join, and cross into and out of an armistice zone, at a station's edge. Quit the game, and set its language back. The log's counts for that run name two zone crossings or more. If they name none, the parser does not know the notices in that language: the check fails, and is filed against `docs/game-log.md` "Zones". ☐
77. **Run the script**: `pwsh scripts/check-acceptance.ps1`, and paste its output, and Part 2's, into the session with Claude. ☐
