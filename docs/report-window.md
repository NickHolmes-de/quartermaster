# The Report Window

A normal window of the UI process, read away from play, in place of `mags report` in a terminal and of `mags label`'s typed answers (`docs/brief.md` "The Overlay" and "Phases"). It is not part of the overlay: it takes all input, the labels included, where the overlay takes none outside its interactive mode (`docs/overlay.md` "The Modes"), and it works with the overlay switched off, so that the overlay can be turned off at once without losing the report (#32). `mags report` and `mags label` stay, for the developer (`docs/app-commands.md`).

Its code: `ReportWindow` over `ReportModel` and `UnplacedPageModel` in the UI, and `ReportAsks`, `ReportPages` and `UnplacedAsks` in the background app. What it adds to the pipe is `docs/app-pipe.md` "The Report Window"; how the UI is started for it is `docs/app-ui.md`.

## Opening It

- **Opened** by the tray's "Report", and at its unplaced entries' page by "Label entries" (`docs/app.md` "The Tray Icon").
- **A window like the settings window**, with a frame, in the taskbar, taking the focus as any window does, since the player clicked the tray to open it. It is activated only by that click, never as the game has the focus (GAME-20).

## The Pages

- **Its pages**, listed beside the page shown: Earnings (aUEC per hour by activity, ship, faction and difficulty, with the spread, and the runs behind the figures), Running costs (by ship and kind, with the hours flown), Losses (by ship), and Fuel between stops (by ship and route, the unnamed legs and the spoiled ones), each with the rows `mags report` prints (`ReportWriter`'s, `docs/ledger-measures.md`), and the unplaced entries ("Labelling the Unplaced Entries"). A table's columns are each as wide as their widest cell, and a column empty in every row is left out, as the console leaves it out. A wide table scrolls sideways.
- **One period at a time**: all time or one month, picked in a list above the pages, so that a message stays under the pipe's bound. The months are those with a run, a running cost or a loss, newest first.
- **Asking for a period** (`askReport`): as the window opens, as the player picks another, and as the link comes back while it is open. The app checks the period is all time or a month as `yyyy-MM` (LOCAL-16), and answers with the months (`reportPeriods`) and one message for each page (`reportPage`), worked out off the dispatcher from `LedgerMeasures.Report` and `LedgerLegs.Report` over the ledger's records, as the debriefs read them, one at a time, the latest asked for meanwhile following it. A period picked while the link is down is asked for as it comes back. Each page waits, saying so, until its own period's answer comes, so that a page never shows one period's figures under another's name; a late answer for a period left behind is dropped. A month no longer offered gives way to all time.
- **What belongs to no month** is on the all-time Earnings page alone: the open runs, the running costs outside runs, the totals kept apart, the changes made while the app was not recording, the labels that match no entry, and how many entries wait for a label. The fuel between stops is over all time on every period's page, and says so on a month's, since its figures are not kept by month.
- **A page that would pass the bound is cut** at its last rows, across its tables in order, to the most that fit, found by halving, so that a long page is written out a few times and not once for each row (`ReportPages.Fit`); the window says how many rows were left out, and that a month shows fewer.

## Labelling the Unplaced Entries

The last page, over no period, in place of `mags label` (`docs/ledger-runs.md` "The Question").

- **What it lists**: each kind of entry the rules can't place, the one with the most first, with its entries and the question `mags label` asks and its answers as buttons; then the running costs of unknown kind by stop, each charge with "Fuel", "Ammunition" and "Repair". A kind of more than one entry has the box "These are not all one thing", which gives each entry its own answers in place of the kind's, and stays ticked for the kind through the lists that follow.
- **Asked for** (`listUnplaced`) as the window opens, as the link comes back, and as "Label entries" brings it forward.
- **An answer** is sent (`setLabel`, with the listing's number, the ID and the choice), and the page's answers are off until the list comes again, so that no second answer names a list since replaced. The background app checks it against the last list it sent: the listing, the ID and a choice offered for it (LOCAL-16); writes the label as a later record (DATA-10, `docs/ledger-runs.md` "A Label"), appended to the ledger's file as `mags label` appends it; then sends the list again, as it does after a refusal or a label it could not write, so that the page never waits for good. An answer taken closes its list, so that a second answer to it is refused. The window then asks for the report's period again, since a label may place entries its pages show.
- **A list over the bound** is cut at its last entries and says how many it left out, and a kind cut short says how many more it has, since an answer for the kind labels them too.

## The Names in It

- **Cleaned** (GAME-22), as the overlay's are, since factions, stops and ships come from the game. The app cleans each cell as the console does (`ConsoleText.Clean`), and the window cleans every cell, title and note again (`UnsafeCharacters.Replace`), so that it trusts nothing from the pipe.
