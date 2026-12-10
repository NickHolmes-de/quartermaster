# The Measures

The part of the ledger (`docs/ledger.md`) on the reports' measures, worked out in code from the runs and the legs, and on recomputing them.

## The Measures

What `mags report` shows, and what the crew member's store holds for the LLM's `query`, worked out in code from the runs, the losses and the legs (`CLAUDE.md` "Ground Rules"). "Visits", "Running Costs by Stop", "Earnings by Place" and "A Day's Route" are kept in code with no caller in the app, since the views answer their questions (#440). The code is `LedgerMeasures.Report`, a plain method that takes the ledger's records and the PC's time zone and gives typed results: each closed run's ship, hours, profit and rate, and for all time and each month the figures by activity, by ship and by contract faction, with the totals kept apart, and the runs and sessions it worked them from, so that the crew member's store takes one derivation (`docs/crew-member-store.md` "The Tables"). Runs that are open are in no figure. The console report prints these figures, and the store's `history` tables take them from the same method.

### A Run's Hours

- **A run's hours** are the session time over its work, from its start to the end of its work ("The Activities" in `docs/ledger-runs.md`). Only the time within sessions counts, from `session.in_game` to `session.end` or a cut-short session's last record. So a run that spans sessions counts the hours played and not the days between.
- **Gaps** in a session while the stream was down count, since the player was still playing.
- **A contract's start** from the log is no earlier than its implied start in the session of its end ("The Activities" in `docs/ledger-runs.md`), so a contract held across sessions, or idle while other work was done, doesn't take their hours. Two contracts taken together from the log don't share time: the one that ends later starts where the other's work ended.
- **Time two runs share** is shared equally between the runs at work then, so that each minute counts once (#49). Two contracts tracked together in an hour (5.0), each paying 10,000 aUEC, show 20,000 aUEC an hour each, which is what the hour earned. A mining run that shares time with a contract gets half of it, which its work span keeps small, since the span leaves out the wait for the refinery.
- **Time in no run's work** counts in no run.

### Hours Flown

The time the player pilots a ship and it is not landed: seated, with `role` `PILOT`, the ship's class known and `landed` false. Time while the stream is down is not counted, since the ship is not known then.

### aUEC per Hour

- **A run's profit** is its earnings, less its costs and the running costs counted against it.
- **Amounts are whole aUEC**: a profit, a running cost and every total of them, so that the parts of a total add back to it exactly. Only a rate, an amount over hours, is fractional, and the report rounds it to whole aUEC an hour.
- **A run's rate** is its profit over its hours. A run of less than a minute's work has no rate of its own, and still counts in the pooled rate.
- **By activity, by ship, by contract faction and by contract difficulty**: for each group, the pooled rate (the profit of its runs over their hours, so that a long run weighs more than a short one), the number of runs, and the spread.
- **The spread** is the runs' rates as their median and quartiles, so that a few odd runs don't skew it as a standard deviation would. With fewer than four runs, each run's rate is shown instead. The LLM's queries are held to the same least count: the queries' connection registers its own `percentile_cont()` over SQLite's, which gives null under four values, and a result with a quartile says the spread in words, so that a spread the books would not give can't be given, and one given can be said as the model says it (`docs/crew-member-query.md` "The Query").
- **Over time**: all time, and each calendar month in the PC's local time, a run in the month of its last earning. The store's views also give a run's day (`docs/crew-member-query.md` "The Views"): a run falls on the day of its last earning, as it falls in that month. `LedgerMeasures.Over` gives the figures of any one period, all time, a month or a day.
- **The calendar** is worked out in one place, `LocalCalendar` in `Mags.Core`, so that the measures, the queries, the LLM's prompt and its number check agree on which day and month a moment falls in: `LocalDate` and `MonthOf` give a moment's local date and month, `InPeriod` says whether it falls in a period named as the measures name it (`all`, `2026-01` or `2026-01-31`), and `Days` cuts a span at the local midnights. It is in Core, not the ledger, since the voice project, which builds the prompt, references only Core.
- **A figure's digits** are written once too: hours and shares to a given number of decimal places by `Decimals.Fixed` in Core, which rounds the decimal a value reads as, half away from zero, so that the console report and the voice's figures (`docs/voice-llm-views.md` "The Ledger's Views") agree in their last digit. Their precisions differ by design: the report's shares to 0.1%, the voice's to a whole percent.

### This Session's Earnings

The overlay's earnings panel (`docs/overlay.md` "Earnings"), worked out in code from the report's own derivation by `LedgerEarnings.Now`, which takes the report, the session the recorder is in and the time now:

- **The session** is the one the recorder is in (`Recorder.Session`), so that a session cut short by a crash is never taken for the current one. With none going on, there is no figure.
- **This session's aUEC per hour**: the session's watched entries so far, all but the spending kept apart (`docs/ledger-runs.md` "Kept Apart"), over its time in the universe so far, from `session.in_game`, less its gaps while the app was not watching (app stopped, or the stream down), so that a gap with no entries doesn't lower the rate. So running costs, open runs' costs, unplaced entries and income kept apart all count, since each moved the balance this session, and only spending the player marked as no activity's is left out. An unwatched change is left out, since when it was made is not known. It is given from 15 minutes in (`LedgerEarnings.RateFrom`), so that one early sale doesn't show as a wild rate, and rounded to 100 aUEC an hour, half away from zero. It is below 0 when the session is down.
- **The open run**: the one started last of the report's open runs with an entry in this session, so that a run left open sessions ago doesn't show as current work, with its activity, its costs so far and its age from its first entry, as the report shows an open run.
- **The last run**: the closed run whose work ended last in this session, with its activity and profit, below 0 for a loss.

### Running Costs Over Time

- **For each ship**, by kind (fuel, ammunition, repair, claim, unknown), all time and each calendar month in the PC's local time, a cost in the month it was paid. `LedgerRunningCosts.Over` gives one period the same way, a day included, with no caller in the app (#440).
- **Per hour flown**: a ship's running costs over its hours flown in the same period.
- **Beside its runs**: a ship's running costs counted against runs, and those outside runs, so that what a ship costs to keep shows beside what it earns. Each cost also names the runs it counts against, and the report shows a run's total beside its profit.
- **The code** is `LedgerRunningCosts`, which `LedgerMeasures.Report` calls. The runs each cost counts against are worked out once, by `LedgerMeasures.RunsAt`, and shared by the runs' profit and the ships' costs. The report holds each cost and, for all time and each month, each ship's costs by kind, hours flown and cost per hour flown. A ship with flown time and no costs is in it with a total of 0. A flight is split at each local midnight, so that a flight across the end of a day or a month counts in each, and a ship that was not flown has no cost per hour.

### What a Loss Cost

What losing a ship cost the player: the claim's fee, and the contracts that failed with it.

- **A loss** is a `ship.lost` record in a session (`docs/ledger.md` "The Log's Other Records"), with its time, the ship's class ("no ship" when the line named none), the reason, the stop at its time ("The Stop at a Time"), and the runs at work then: the closed runs whose work spans it, and the open runs of its session that started before it, so that a run left open sessions ago is not said to be at work.
- **The claim's fee**: the debit of the claim for this loss ("The Claim's Debit" in `docs/ledger-runs.md`), as a positive figure, where the rules placed it as a claim; none while no claim for it with a debit is seen, or when a label for that entry placed it elsewhere, so that the fee here and the ship's running costs agree.
- **The contracts failed with it**: those whose first `failed` record came within 60 s after the loss, at its time included, so that a contract the player abandons later is not counted, each with its faction (as a contract run's, "A Contract's Faction" in `docs/ledger-runs.md`) and difficulty, from the first definition, ID, game and issuer any of the contract's records holds. A failure within 60 s of two losses goes to the later, the closer, so that it counts once.
- **What a failed contract would have paid**: the median earning of the closed contract runs of its `definition` that were paid, rounded half away from zero to whole aUEC, from three runs, so that one odd reward is never said to be usual; with fewer, none. It is what that contract usually pays, never its offered reward, which no source gives (`docs/crew-member-facts.md` "What Is Happening Now").
- **The cost** is the claim's fee and what the failed contracts would have paid, the parts known added up, with whether every part is known, so that a cost with a part missing is never said as the whole. The claim's fee is also a running cost of the ship ("Running Costs" in `docs/ledger-runs.md`), so a loss's cost is never added to the running costs: `losses`' description says so.
- **A contract failed with it** is any whose `failed` record comes in the window, whichever ship or run it was: the log ties no failure to a loss. How soon a contract fails after a loss is not yet seen in a log, so the 60 s are the developer's play's to confirm.
- **In the report**: for all time and each month, by ship, the losses, the claims' fees, the contracts failed with them and the cost. A loss falls in the month of its time in the PC's local time. A ship's cost with a part not known is printed as "at least" that, or "not known" when no part is, and a ship with no claim's fee known shows "no claim seen", never a fee of 0.
- **The code** is `LedgerLosses`, called by `LedgerMeasures.Report`, which gives each loss with its parts (`LossFigure`, `FailedContract`) and the figures by ship and period (`LossPeriod`, `ShipLosses`) in the report's `Losses` and `LossPeriods`, from the same derivation as the runs: the claims with their losses and fees are the run set's `Claims`, worked out once by `LedgerRuns.Derive`.

### Fuel Between Stops

- **By ship and route**, for each kind of fuel: the number of legs, and the fuel used as a share of the tank, as the median and quartiles across the legs flown, as for the runs' rates. With fewer than four legs, each leg's fuel used is shown instead. A route of a single leg is shown, since one leg is still what that trip took.
- **All legs flown** count, whichever game version they were flown on, so that a patch never empties the figures (#59). Fuel use seldom changes between patches, and the median corrects itself as new legs come in.
- **A route whose legs span game versions** is noted in the report, with the versions they were flown on, so that the player sees where a patch may have changed the fuel a trip takes. The version is a record's `game`, without its channel or build: `4.10` and `4.9` differ.
- **Beside the routes**: the unnamed legs, each with its ship, time and fuel used, and the other spoiled legs counted by reason ("What Spoils a Leg" in `docs/ledger-legs.md`). A reason's words are kept once, beside `LegSpoiler` (`LegSpoilers`, `reason.Words`: "refilled on the way", "cut short", "not watched", "ship changed", "flown as crew", "a stop with no name"), so that the report and the store's views say a reason alike.
- **The order**: by ship, and within it each route followed by its return, so that the two are read together.
- **The code** is `LedgerLegs.Report`, a plain method that takes the ledger's records, and the mapping to the stops' keys where there is a store ("Routes" in `docs/ledger-legs.md`), and gives typed results: each leg, the figures by ship, route and kind, the unnamed legs and the counts of spoiled ones. The console report prints them, and the store's `history` tables take them from the same method.

### The Fuel a Leg Usually Takes

The derived reading (`docs/brief.md` "Derived Readings"): before a trip, the fuel the next leg usually takes in this ship, against what is in the tank. A front end shows it later. The overlay or the LLM asks it with what the game shows now: the ship's class, the stop the ship is at, the quantum target's destination, and the fuel in the tank.

- **The query** is `LedgerLegs.Usual`, which takes the ledger's records, the ship, the two stops' names, the fuel of each kind now and the mapping to the stops' keys, and draws on every leg of that ship between the two stops' keys ("Routes" in `docs/ledger-legs.md`), so that a target the store maps to the same place as another entity name finds both's legs. It gives, for each kind: the legs it is drawn from, the median fuel used, the most any of them used, and what would be left in the tank after each, below 0 when the tank would run dry. The code works out what is left, so that the caller adds nothing up (`CLAUDE.md` "Ground Rules"). A stop with no name gives no reading, and a ship and route with no leg that counts gives no kind.
- **All legs count**, whichever game version they were flown on, as in the report ("Fuel Between Stops").
- **From three legs**: with fewer than three legs of that ship and route, it gives the legs it has and no median, so that one odd trip is never said to be usual.
- **A kind with no reading now**, as the quantum fuel on 4.10, has no figure left in the tank, and its usual use is still given where legs have it.
- **On 4.10 the stop the ship is at** is named by the last jump's arrival, as a stop is ("A Stop's Name" in `docs/ledger-legs.md`). With none in the session, it is the route line's start (`TripNow.Start`), keyed through the store as a leg's start is, so that a first trip from a hangar has a figure. With neither, there is no reading.
- **What the game shows now** is `CurrentTrip`, in `Mags.Ledger`, which follows the recorder's own input (`GameEvent`), fed beside the recorder in `App`: the ship's class while the player sits in it, and whether as its pilot; the stop, the destination of the target the last jump in this session arrived at; the quantum target's destination while one is set, until its arrival; the hydrogen and quantum fuel in the tank; and the name of the jurisdiction last entered, from `Game.log`'s line as the context takes it. A join, a leave, a quit and the game's start or stop forget it all, and the stream ending forgets the seat and the fuel. The game-state layer holds no name ("The Game-State Layer" in `docs/game.md`), so the names come from the same input as the legs', and a stop is named as a leg's is. The store's `now`, `trip_fuel` and `ship_now` read it (`docs/voice-llm-views.md` "The Ledger's Views", "The Places' Views and Functions").

### The Stop at a Time

What the measures below take as where something happened: on 4.10, the stop in effect at a time is the destination of the last `quantum` record with `arrived` before it in the same session, as a stop is named ("A Stop's Name" in `docs/ledger-legs.md`), so that a payment made on foot in a station counts at that station. Before the session's first arrival there is none. On 5.0 it is the `location` in the record's context. It is a raw name, mapped through the store of places only where it is shown or sent (`docs/locations.md` "Stops Named by the Store"). The code is one method, `LedgerLegs.StopAt`, shared by the measures below: it takes the records and gives the stop at any time asked, the session being that of the last record at or before it.

### Visits

Kept in code with no caller in the app: the view `stops` answers when the player was last somewhere (#440).

- **A visit** is a stop's arrival ("A Stop" in `docs/ledger-legs.md`): the landing or the quantum arrival that begins it, with the stop's name and the ship. A leg that was spoiled still arrives, so its arrival is a visit; a leg cut short has none.
- **The query** is `LedgerLegs.Visits`, which takes the records and a set of raw stop names (the entity names the store gives a place and every place under it), and gives the count of visits to any of them and the last one's time and ship. The names are compared as the game writes them, case ignored, as the store's entity names are.

### Running Costs by Stop

Kept in code with no caller in the app: the view `running_costs` answers where the player paid (#440).

- **Each running cost** ("Running Costs" in `docs/ledger-runs.md`) is placed at the stop at its time ("The Stop at a Time"); one paid before the session's first arrival is at "no stop".
- **By the stop's key**, as the routes are ("Routes" in `docs/ledger-legs.md`): two entity names the store of places maps to one place are one stop, shown by the raw name of its first payment.
- **By stop and kind**, over a period (all time, a calendar month or a day in the PC's local time, a cost in the month or on the day it was paid): the payments, their total, the median payment, and the time of the last. A kind may be one of fuel, repair, ammunition and claim, or all of them with unknown.
- **The unknown** are counted at each stop beside the kind asked for, since on 4.10 the rules can't tell the kinds apart until the player labels them.
- **What it is**: the amounts the player paid, each a whole refill, repair or rearm as the game charged it. The ledger holds no amount of fuel bought, so it gives no price per unit, and it is never the market's price.
- **The code** is `LedgerRunningCosts.ByStop`, which takes the records, the costs `LedgerMeasures.Report` places, the period, the kind (or none for every kind together) and the mapping to the stops' keys, and gives each stop's payments, total, median and last time, the most paid first.

### Earnings by Place

Kept in code with no caller in the app: the view `runs` answers where the player earns (#440).

- **A closed run belongs** to the stop in effect at the end of its work ("The Activities" in `docs/ledger-runs.md`, "The Stop at a Time"): where a trade's goods were sold, a mining run's refined ore was sold, or a contract's reward was paid. That is where the money came in, which is the place the player asks about; the stops it flew through on the way are left out, since splitting a run's profit between them would be a figure the ledger can't stand behind.
- **By stop**, over a period, all time, a month or a day, a run in it as in "aUEC per Hour": each stop's runs, profit, hours and pooled rate, as "aUEC per Hour" works them out for a group, with the spread from four runs. A run with no stop at its end is in the group "no stop". The stops are told apart by their keys, as the routes are ("Routes" in `docs/ledger-legs.md`), and a stop is shown by the raw name of the run whose work ended there first.
- **By body**: a caller would sum the groups by stop through the store of places, each stop to the planet or moon it is on or around (`PlaceIndex.BodyOf`), with the pooled rate from the sums and no spread. A stop the store doesn't know, or one around no planet or moon, stays a group of its own.
- **The code** is `LedgerMeasures.ByStop`, which takes the records, the report `LedgerMeasures.Report` gave for them, the period and the mapping to the stops' keys, and gives each stop's group of runs, the largest profit first.

### A Day's Route

Kept in code with no caller in the app: the view `legs` answers where the player has been on a day (#440).

- **The legs** whose departure falls on a calendar day in the PC's local time, in the order flown, whatever their sessions: each with its ship, its two stops' names (none for an unnamed stop), and its hydrogen used, or its reason when spoiled ("What Spoils a Leg" in `docs/ledger-legs.md`), as `LedgerLegs.Report` derives them.
- **A leg in flight**, with no arrival yet, is left out until it arrives.
- **The code** is `LedgerLegs.Day`, which takes the report `LedgerLegs.Report` gave, the day and the PC's time zone: a filter on the report's legs, so that the day's legs and the report's are one derivation.

## Recomputing

A changed rule, a new label or a changed answer recomputes the whole history at the next load, from the raw events and the labels. So does a changed rule for the stops, the legs or what spoils one: every leg is derived again from the `landing`, `quantum`, `fuel` and other records, and no leg is ever stored or named by a label. Nothing derived is stored, so nothing has to be migrated. A label names an entry or a kind of entry, never a run, so that a run the new rule draws differently leaves no label pointing at nothing.

- **It stays cheap as the ledger grows**: every derivation is linear or close to it in the ledger's size, a walk over the records in time order or a binary search, never a scan of every record or run for each one. So the runs, the hours and the running costs are worked out in passes that keep the runs at work as they go, the landings are indexed by session, and the contract marks are kept sorted. `LedgerScaleTests` runs a ledger of a few thousand records through the report. The read itself takes the file in pooled chunks and parses each line once (`docs/app-files.md` "The Ledger's File").
