# Measuring

The part of the background app (`docs/app.md`) on how it is measured against the brief's targets, with voice loaded.

The targets are the brief's ("Runs on Its Own"), one set, measured with voice loaded (`docs/voice.md` "Loading Voice"): memory that never grows over a session, few garbage collections, and under 0.5 % of one core while recording. The working set has no target: voice's two models, about 720 MB, are its accepted cost, and a feature that adds to it says by how much. `pwsh scripts/measure.ps1` measures them on the published app (`pwsh scripts/publish.ps1` first), so that it is the executable the player runs that is measured, and not a debug build.

- **While recording**: start the published app, play with it running, and run `pwsh scripts/measure.ps1 -Minutes 30` in another terminal. It samples the app's working set and private bytes every 5 seconds (`-IntervalSeconds`), and takes its processor time at the first sample and the last. It reports the peak and the average working set, the growth, the CPU as a share of one core over the whole time, and the garbage collections. The game's running and the stream's answering are what make it recording.
- **Idle**: with the game not running, the same command measures the app idle. `-Launch` starts the published app, waits for the log to say voice is ready or push-to-talk did not start (at most 2 minutes), then 5 seconds more, so that its start-up is not counted, measures, and stops it, so that the idle app is measured with nothing else to set up. Voice loads with it, as it always does.
- **The working set** is reported, its peak and its average, with no target; the growth, the CPU and the collections are what is judged.
- **The growth**: the samples after a warm-up of 2 minutes (`-WarmupMinutes`) are cut into quarters, and the memory grows when the last quarter's average is above the first's by more than 2 MB or 2 % of the first, whichever is larger, for the working set or the private bytes. Quarters, not the peak, so that one short rise, such as a recognition's, is not taken for growth; the private bytes too, since Windows can trim the working set while the app's own memory still grows. It needs 8 samples after the warm-up, or it is not judged. `-Id` measures any process by its id instead, as a dry run of the rule: a PowerShell process that adds 1 MB a second gives `GROWS` with +81 MB over 2 minutes, and one that sleeps gives `flat`.
- **The garbage collections** are read from the app's log ("The App's Log" in `docs/app-files.md`), so that no package, no EventPipe session and nothing attached to the process is needed, and a session can be read after it ends. The first and the last line written during the measuring give the collections an hour of each generation between them; a line from before it is not used, since with `-Launch` it is the line the app writes as it starts, and would count the start-up's collections as the idle app's. **Gen 2's target is at most 6 an hour**, one every 10 minutes, judged only when the two lines are at least 10 minutes apart, so that one collection in a short run is not taken for 12 an hour; with fewer than two lines, or closer ones, the line says the collections are not judged. The idle app makes none, and the target leaves a session's recording, which allocates more, room while still catching a collector that runs a full collection every few minutes. Gen 0 and 1 are reported without a target, since gen 2 is the costly one. A query over the single-instance channel was not chosen, since it adds a protocol to the app for a figure the log already holds.
- **The output** is one line, with no process id, path or name, so that it can be pasted into an issue (`CLAUDE.md` "Ground Rules"). It exits 0 when the CPU's and gen 2's targets are met and the memory is flat, 1 when either target is missed or the memory grows, and 2 when the app can't be measured.
- **The idle figure does not grow with the ledger**: the records read at the start are released once the recorder has resumed from them (`BackgroundApp.ResumeLater`, which posts from a synchronous method so that `RunAsync`'s state machine keeps no closure over them), and a query's read holds only one chunk of the file at a time.
- **The parsed records are not kept**: the `history` tables hold the ledger's derived model in memory, built again only when the file has changed (`docs/crew-member-store.md` "The Tables"), and the debriefs and the trip's callout read and derive the ledger when they run, as the `report` command does. A second copy of the records would add memory that grows with the ledger for a gain too small to measure: a whole `report`, with the process's start, takes about 19 ms over the developer's 85 KB ledger. The idle run below is flat with nothing kept.
- **The crew member's store** (`docs/crew-member-store.md` "The Tables"), with SQLite loaded and the developer's ledger and store of places in its tables, adds about 3 to 5 MB to the average working set idle: two runs each of `measure.ps1 -Launch -Minutes 4 -WarmupMinutes 1` against the build before it gave 735.2 MB against 732.6 MB, and 729.5 MB against 724.8 MB, flat in all four. It grows with the ledger, since its history is the ledger's derived model.
- **The universe's file**, loaded in place of the JSON store of places (`docs/universe-store.md` "Its Memory"), costs nothing the measure shows with the places alone (0.34 MB on LIVE 4.10): `measure.ps1 -Launch -Minutes 5` gave an average working set of 730.4 MB with it against 731.3 MB with the JSON store, flat in both, the CPU 0.04 % and 0.09 % of one core. The ships', items', blueprints', contracts' and mining's tables bring the file to 3.51 MB, which the same measure is to show once they are in.
- **A target missed** is filed as a `bug`, with the line the script printed.

The results of `measure.ps1` on the developer's PC, the app published from the commit named:

| Run | Commit | Line |
|---|---|---|
| Idle, voice loaded, `-Launch -Minutes 45` | 589156b | measure ok: 45.0 min, 539 samples. Working set peak 736.7 MB, average 734.0 MB. Growth, last quarter on first: working set +4.1 MB (allowed 15.0), private bytes +4.0 MB (allowed 27.0): flat. CPU 0.08 % of one core (target under 0.5 %: met). Collections an hour: gen 0 0.0, gen 1 0.0, gen 2 0.0 (target at most 6: met), over 40.0 min |

- **The start-up's collections**: the app makes two full collections in its first 5 minutes, while it loads voice and the store, and none after, idle. Counted from the line written as it starts, they read as 3 an hour over 40 minutes and 24 an hour over 5, which is why only lines written during the measuring are used.
- **A session while recording** is measured when the developer next plays, with `measure.ps1 -Minutes 30` beside the game, and its line goes into this table.

## The UI Executable

The UI executable ("The UI Executable" in `docs/app.md`) has targets of its own with the overlay shown beside the game, set from the measurements below, since the overlay runs beside the game for a whole game session, and the background app's targets don't fit it: its working set is Avalonia's and Skia's, not voice's, and it writes no log to count collections from. Avalonia stays the overlay's renderer while it meets them.

- **Memory that does not grow** once the overlay has settled, by the growth rule above, after a warm-up of 5 minutes from the overlay's first frame over the game, so that the step as it first draws over it (#564) is not counted, and would otherwise read as growth in every run, hiding a real climb, over at least 30 minutes.
- **Under 0.5 % of one core** while its reading does not change, the background app's own target, since the two run beside the game together. A reading that changes says what it costs when it is added.
- **A working set of at most 150 MB**, judged on the peak, so that the UI stays small beside voice's models. The background app's working set has no target, since voice's models are an accepted cost, but the UI holds no such model, and a target keeps it from creeping as windows are added. 150 MB is the measured 95 MB with room for the report window's and later readings' controls, which the same process shows.
- **Its collections are not judged**, since it writes no log.
- **Missed**, a target is filed as a `bug` with the line the script printed; one Avalonia can't meet is the case for the Direct2D fallback (ADR 0043).

Its first figures, on the developer's PC, with the one window that says whether it reached the background app:

| Figure | Result |
|---|---|
| `MagsUI.exe` | 18.2 MB, with 18.0 MB of Avalonia's native DLLs beside it (`libSkiaSharp.dll` 11.1 MB, `av_libglesv2.dll` 5.1 MB, `libHarfBuzzSharp.dll` 1.7 MB); the background app's `Mags.exe` is 16.5 MB |
| Start to a visible window | 191 ms (median of 7 starts), 361 ms for the first after the publish |
| Working set with the window shown | about 77 MB |

- **How the start was timed**: a throwaway script starts the executable, polls every 5 ms until its main window exists and is visible (`IsWindowVisible`), and stops it 1.5 s later, after reading its working set. So the figure is the time until the window is shown; its first frame was not timed apart.

**With the overlay shown**: show the overlay from the tray's "Overlay", then run `pwsh scripts/measure.ps1 -Ui -Minutes 30` beside the game. `-Ui` samples the running `MagsUI.exe` in place of the background app, as the background app is sampled, and reports one line in the same form, judged against the targets above, with a warm-up of 5 minutes unless `-WarmupMinutes` is given; its collections are not read, since the UI writes no log. `-Launch` is refused with `-Ui`, since only the background app shows the overlay, and the script can't tell what the UI shows, so the overlay is shown first by hand.

| Run | Commit | Result |
|---|---|---|
| `-Ui -Minutes 10 -WarmupMinutes 1`, the game running for part of it | f20e433, with #561's changes before its review, whose label read "(UI, overlay shown)" | measure MISSED (UI, overlay shown): 10.0 min, 120 samples. Working set peak 95.5 MB, average 84.6 MB. Growth, last quarter on first: working set +12.2 MB (allowed 2.0), private bytes +65.8 MB (allowed 2.0): GROWS. CPU 0.22 % of one core (no target yet) |
| Sampled every 10 s for 6 min just after, the game running | the same | working set 95.2 to 95.4 MB, private bytes 190.2 to 190.3 MB, flat; about 0.1 s of CPU, near 0.03 % of one core |

- **The growth is one step**, not a climb: the memory rose once in the first run, and held flat after it. Its cause is #564; the warm-up leaves it out. Taken against the targets, the working set (95.5 MB peak) and the CPU are met, and the memory is flat once settled; a run of 30 minutes beside the game with the warm-up is still to judge it in full.
- **The overlay over the game**: the developer ran the game in borderless windowed mode with the overlay and the settings window shown, and both drew over it. On the published executable, the overlay took no click and left the focus where it was: `WindowFromPoint` at its middle gave the window beneath, and the foreground window did not change as it showed.

## With Voice

Voice's models load with the app and are held until it exits (`docs/voice.md` "Loading Voice"), so `measure.ps1` measures the app with them loaded. Their own figures, the cost of each model, its load time and the times to a reply, are measured apart, by `mags voice measure` (`VoiceMeasure` in `src/Backend/Mags/ConsoleCommands/`), a console command of the published executable that loads both models in its own process as the background app does, and prints figures only, with no detail of the PC.

- **What it does**: it takes the working set and the private bytes, then loads the speech model and the voice, and takes the working set after each; it measures the CPU idle with both loaded; it recognises a clip five times (`--repeats`), timing the release to the text and to the command, as `Recogniser` times them in the app's log; it speaks the first sentence of `test-speech`'s answer five times, timing the start to its first samples; then it frees both, and takes the working set, the private bytes and the idle CPU again. Each idle period is 10 seconds (`--idle-seconds`).
- **The clip** is `--clip`, a 16 kHz mono 16-bit WAV file of a command; without one, the voice speaks "Deploy landing gear." and that is resampled and recognised. **The models** are the player's in the app's folder, or `--speech-model` and `--voice-folder`, checked against their pins all the same.
- **The time to the first spoken word** of a reply in words is the release to the command, then the voice to its first samples, with the voice loaded or still to load. An answer's adds the LLM's time to its first sentence ("The Models" in `docs/voice-llm-models.md`). A command's reply is a clip or the tone, which play at once.

The results of `voice measure --idle-seconds 30`, on the developer's PC:

| Figure | Result |
|---|---|
| The speech model loaded | +201 MB working set, loaded in about 0.4 s |
| The voice loaded too | +510 MB more, 723 MB in all, loaded in about 1.5 s |
| Idle with both loaded | CPU 0.00 % of one core |
| Recognising a 1.5 s command | Release to text and to the command 208 ms (median of 5); about 4 cores, its 4 threads, while it runs; matched 5 of 5 |
| The voice to its first samples | 536 ms for a sentence of 23 words (median of 5), 7.6 s of speech made a second; about 4 cores while it runs |
| Release to the first spoken word, with no LLM | 744 ms with the voice loaded, 2.2 s with it to load |
| Both freed again | Working set +61 MB and private bytes +50 MB over before loading; CPU 0.00 % of one core |

- **The voice's memory is not given back when it is freed**: the speech model gives back all but 4 MB, but sherpa-onnx and onnxruntime keep about 50 MB committed. Each further load and free adds 2 to 4 MB, and every few a step of about 90 MB: after 20 the app held about 160 MB over what it held before loading. Unloading their DLLs, compacting the heaps, `HeapOptimizeResources` and the segment heap together still leave about 32 MB. So the voice is loaded once, as the app starts, and freed only at its exit (`docs/voice.md` "Loading Voice"): nothing is freed and loaded again within a run, so the memory stays flat, and the CPU target is met.
- **The silent mode saves the voice's row**: the speaker loads no speaking voice while it is on at the start (`docs/voice.md` "The Silent Mode"), so the background app holds about 510 MB less, and keeps the speech model's 201 MB. `voice measure` run again as the mode was built gave the same: the voice added 510 MB over the speech model's 201 MB, loaded in 1.4 s. Switched on during a run, it saves nothing until the next start, since the voice is not freed within a run.
- **After a recognition**, its threads spin for about 0.2 s of CPU before they sleep, so a short idle period just after one shows a share above 0; over 30 seconds it is under 1 %, and it does not recur.
- **The app idle with voice loaded and the times in the running app** are seen with the developer's own button and microphone, as they use the app in play.
