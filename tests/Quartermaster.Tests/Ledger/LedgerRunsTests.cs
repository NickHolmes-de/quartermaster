using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

/// <summary>The records are made up: each test writes the events its rule reads.</summary>
public class LedgerRunsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly LedgerContext InFlight = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = false };
    private static readonly LedgerContext OnThePad = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = true, Armistice = "inside" };
    private static readonly LedgerContext OnFoot = new() { Seat = "ON_FOOT", Armistice = "inside", Monitored = "inside" };

    private static DateTimeOffset At(int minutes, int seconds = 0) => T0.AddMinutes(minutes).AddSeconds(seconds);

    private static LedgerRecord SessionStart(DateTimeOffset session) =>
        new() { Kind = LedgerKinds.SessionStart, Time = session, Session = session };

    private static LedgerRecord InGame(DateTimeOffset session, int secondsAfter = 20) =>
        new() { Kind = LedgerKinds.SessionInGame, Time = session.AddSeconds(secondsAfter), Session = session };

    private static LedgerRecord Balance(DateTimeOffset time, long value, LedgerContext? at = null, DateTimeOffset? session = null) =>
        new() { Kind = LedgerKinds.Balance, Time = time, Value = value, At = at, Session = session ?? T0 };

    private static LedgerRecord Contract(DateTimeOffset time, string state, string title = "Made-up delivery", string? issuer = "Made-up Guild", int? done = null, int? total = null) =>
        new()
        {
            Kind = LedgerKinds.Contract,
            Time = time,
            State = state,
            Title = title,
            Issuer = issuer,
            Objectives = done is null ? null : new LedgerObjectives { Done = done, Total = total },
            Session = T0,
        };

    private static LedgerRecord KindLabel(LedgerMatch match, string place, string? activity = null, string? part = null, string? cost = null, int minute = 100) =>
        new() { Kind = LedgerKinds.Label, Time = At(minute), For = LabelFor.Kind, Match = match, Place = place, Activity = activity, Part = part, Cost = cost };

    private static LedgerRecord EntryLabel(DateTimeOffset time, long amount, string place, string? activity = null, string? part = null, string? cost = null, int minute = 100) =>
        new() { Kind = LedgerKinds.Label, Time = At(minute), For = LabelFor.Entry, Entry = time, Amount = amount, Place = place, Activity = activity, Part = part, Cost = cost };

    /// <summary>A session that joined at the start of the test and is in the universe 20 s later.</summary>
    private static List<LedgerRecord> Session() => [SessionStart(T0), InGame(T0)];

    [Fact]
    public void Entries_TheFirstBalanceAndAnUnchangedOne_AreNoEntry()
    {
        var entries = LedgerEntries.Derive(
        [
            Balance(At(1), 1000, InFlight),
            Balance(At(2), 1000, InFlight),
            Balance(At(3), 1500, InFlight),
        ]);

        var entry = Assert.Single(entries);
        Assert.Equal(500, entry.Amount);
        Assert.Equal(At(3), entry.Time);
        Assert.Equal(At(2), entry.From);
        Assert.True(entry.IsWatched);
        Assert.Same(InFlight, entry.Context);
    }

    [Theory]
    [InlineData(LedgerKinds.AppStop)]
    [InlineData(LedgerKinds.AppStart)]
    [InlineData(LedgerKinds.GameStop)]
    [InlineData(LedgerKinds.GameStart)]
    [InlineData(LedgerKinds.Telemetry)]
    public void Entries_AChangeAcrossAGap_IsUnwatchedAndHasNoContext(string gap)
    {
        var entries = LedgerEntries.Derive(
        [
            Balance(At(1), 1000, InFlight),
            new LedgerRecord { Kind = gap, Time = At(2), State = TelemetryStates.Down },
            Balance(At(10), 2000, InFlight),
        ]);

        var entry = Assert.Single(entries);
        Assert.False(entry.IsWatched);
        Assert.Null(entry.Context);
        Assert.Equal(At(1), entry.From);
        Assert.Equal(At(10), entry.Time);
    }

    [Fact]
    public void Entries_TheStreamComingUp_IsNoGap()
    {
        var entries = LedgerEntries.Derive(
        [
            Balance(At(1), 1000, InFlight),
            new LedgerRecord { Kind = LedgerKinds.Telemetry, Time = At(2), State = TelemetryStates.Up },
            Balance(At(3), 1200, InFlight),
        ]);

        Assert.True(Assert.Single(entries).IsWatched);
    }

    [Fact]
    public void Runs_AnUnwatchedEntry_IsInNoRunAndIsReported()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 1000, InFlight),
            new LedgerRecord { Kind = LedgerKinds.AppStop, Time = At(2), Session = T0 },
            Balance(At(10), 6000, InFlight),
        ]);

        Assert.Empty(set.Runs);
        Assert.Empty(set.Unplaced);
        Assert.False(Assert.Single(set.Unwatched).IsWatched);
    }

    [Fact]
    public void Runs_ASessionWrittenTwice_StillGivesTheRun()
    {
        // A batch appended again after a write that failed part-way: the session is there twice, end and all.
        var end = new LedgerRecord { Kind = LedgerKinds.SessionEnd, Time = At(20), Session = T0, How = SessionEnds.Left };
        var set = LedgerRuns.Derive(
        [
            .. Session(), end,
            .. Session(), end,
            Balance(At(1), 1000, InFlight),
            Balance(At(10), 51_000, InFlight),
        ]);

        Assert.Equal(50_000, Assert.Single(set.Runs).Earnings);
    }

    [Fact]
    public void Rules_ACreditInFlight_IsAContractsReward()
    {
        var set = LedgerRuns.Derive([.. Session(), Balance(At(1), 1000, InFlight), Balance(At(10), 51_000, InFlight)]);

        var run = Assert.Single(set.Runs);
        Assert.Equal(Activities.Contract, run.Activity);
        Assert.True(run.IsClosed);
        Assert.Equal(50_000, run.Earnings);
        Assert.Equal(0, run.Costs);
        Assert.Equal(At(10), run.WorkEnd);
        Assert.Equal(T0, run.Session);
    }

    [Fact]
    public void Rules_ACreditOnFootOrLanded_IsNotAReward()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 1000, InFlight),
            Balance(At(2), 2000, OnFoot),
            Balance(At(3), 3000, OnThePad),
        ]);

        Assert.Empty(set.Runs);
        Assert.Equal(2, set.Unplaced.Count);
    }

    [Fact]
    public void Rules_ADebitLandedInAnArmisticeZone_IsTheShipsRunningCostOfUnknownKind()
    {
        var set = LedgerRuns.Derive([.. Session(), Balance(At(1), 10_000, OnThePad), Balance(At(2), 9_400, OnThePad)]);

        var cost = Assert.Single(set.RunningCosts);
        Assert.Equal(EntryPlace.RunningCost, cost.Place);
        Assert.Equal(RunningCosts.Unknown, cost.CostKind);
        Assert.Equal("AEGS_Example", cost.Ship);
        Assert.Equal(-600, cost.Entry.Amount);
        Assert.Empty(set.Runs);
    }

    [Fact]
    public void Rules_ARunningCostInRefuelMode_IsFuel()
    {
        var refuel = new LedgerContext { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = true, Armistice = "inside", Mode = "REFUEL" };

        var set = LedgerRuns.Derive([.. Session(), Balance(At(1), 10_000, refuel), Balance(At(2), 9_000, refuel)]);

        Assert.Equal(RunningCosts.Fuel, Assert.Single(set.RunningCosts).CostKind);
    }

    [Fact]
    public void Rules_ADebitInFlightOrOnFoot_IsUnplaced()
    {
        var set = LedgerRuns.Derive([.. Session(), Balance(At(1), 10_000, InFlight), Balance(At(2), 9_000, InFlight), Balance(At(3), 8_000, OnFoot)]);

        Assert.Equal(2, set.Unplaced.Count);
        Assert.All(set.Unplaced, placed => Assert.Equal(EntryPlace.Unplaced, placed.Place));
    }

    [Fact]
    public void Rules_ACreditJustAfterAContractCompletes_IsThatContractsRewardWhateverTheContext()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Contract(At(1), ContractStates.Tracked, done: 0, total: 1),
            Balance(At(2), 1000, OnFoot),
            Contract(At(5), "completed"),
            Balance(At(5, 6), 21_000, OnFoot),
        ]);

        var run = Assert.Single(set.Runs);
        Assert.Equal("Made-up delivery", run.Title);
        Assert.Equal("Made-up Guild", run.Issuer);
        Assert.Equal(20_000, run.Earnings);
        Assert.False(run.StartIsImplied);
        Assert.Equal(At(1), run.Start);
    }

    [Fact]
    public void Rules_ACreditAfterAContractGoesUntrackedWithAllObjectivesDone_IsItsReward()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(2), 1000, OnFoot),
            Contract(At(5), ContractStates.Untracked, done: 3, total: 3),
            Balance(At(5, 4), 9000, OnFoot),
        ]);

        Assert.Equal(8000, Assert.Single(set.Runs).Earnings);
    }

    [Fact]
    public void Rules_ACreditAfterAContractGoesUntrackedUnfinished_IsNoReward()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(2), 1000, OnFoot),
            Contract(At(5), ContractStates.Untracked, done: 1, total: 3),
            Balance(At(5, 4), 9000, OnFoot),
        ]);

        Assert.Empty(set.Runs);
        Assert.Single(set.Unplaced);
    }

    [Fact]
    public void Rules_ACreditTooLongAfterTheCompletion_IsNotItsReward()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(2), 1000, OnFoot),
            Contract(At(5), "completed"),
            Balance(At(5, 11), 9000, OnFoot),
        ]);

        Assert.Empty(set.Runs);
    }

    [Fact]
    public void Runs_AContractWithNoRecords_StartsWhenTheLoadingScreenClosed()
    {
        var set = LedgerRuns.Derive([.. Session(), Balance(At(1), 1000, InFlight), Balance(At(10), 51_000, InFlight)]);

        var run = Assert.Single(set.Runs);
        Assert.True(run.StartIsImplied);
        Assert.Equal(T0.AddSeconds(20), run.Start);
    }

    [Fact]
    public void Runs_TheSecondContract_StartsWhereTheFirstEnded()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 1000, InFlight),
            Balance(At(10), 51_000, InFlight),
            Balance(At(30), 91_000, InFlight),
        ]);

        Assert.Equal(2, set.Runs.Count);
        Assert.Equal(At(10), set.Runs[1].Start);
        Assert.Equal(At(30), set.Runs[1].WorkEnd);
    }

    private static readonly LedgerMatch PurchaseOnFoot = new() { Credit = false, Seat = "ON_FOOT", Armistice = "inside", Monitored = "inside" };

    [Fact]
    public void Runs_ACostALabelGivesAContract_GoesToTheNextRewardInTheSameSession()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 10_000, OnFoot),
            Balance(At(2), 9_000, OnFoot),
            Balance(At(10), 50_000, InFlight),
            KindLabel(PurchaseOnFoot, LabelPlaces.Run, Activities.Contract, RunParts.Cost),
        ]);

        var run = Assert.Single(set.Runs);
        Assert.Equal(2, run.Entries.Count);
        Assert.Equal(1_000, run.Costs);
        Assert.Equal(41_000, run.Earnings);
    }

    [Fact]
    public void Runs_ACostWithNoRewardYet_IsAnOpenRunWithItsCosts()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 10_000, OnFoot),
            Balance(At(2), 9_000, OnFoot),
            KindLabel(PurchaseOnFoot, LabelPlaces.Run, Activities.Contract, RunParts.Cost),
        ]);

        var run = Assert.Single(set.Runs);
        Assert.False(run.IsClosed);
        Assert.Null(run.WorkEnd);
        Assert.Equal(1_000, run.Costs);
    }

    [Fact]
    public void Runs_AContractThatFailed_IsClosedWithItsCostsAndNoEarning()
    {
        var cost = new LedgerContext { Seat = "ON_FOOT", Contract = new LedgerContractRef { Title = "Made-up delivery", Issuer = "Made-up Guild" } };
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Contract(At(1), ContractStates.Tracked),
            Balance(At(2), 10_000, cost),
            Balance(At(3), 9_000, cost),
            Contract(At(8), "failed"),
            KindLabel(new LedgerMatch { Credit = false, Seat = "ON_FOOT" }, LabelPlaces.Run, Activities.Contract, RunParts.Cost),
        ]);

        var run = Assert.Single(set.Runs);
        Assert.True(run.IsClosed);
        Assert.Equal(At(8), run.WorkEnd);
        Assert.Equal(0, run.Earnings);
        Assert.Equal(1_000, run.Costs);
        Assert.Equal(At(1), run.Start);
    }

    [Fact]
    public void Runs_AMiningRunAcrossSessions_IsOneRunThatEndsAtTheRefineryFee()
    {
        var second = At(60);
        var mining = new LedgerMatch { Credit = false, Seat = "ON_FOOT" };
        var fee = new LedgerMatch { Credit = false, Seat = "ON_FOOT", Armistice = "inside" };
        var sale = new LedgerMatch { Credit = true, Seat = "ON_FOOT", Armistice = "inside" };
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 100_000, new LedgerContext { Seat = "ON_FOOT" }),
            Balance(At(2), 99_000, new LedgerContext { Seat = "ON_FOOT" }),
            SessionStart(second),
            InGame(second),
            Balance(At(61), 98_500, new LedgerContext { Seat = "ON_FOOT", Armistice = "inside" }, second),
            Balance(At(62), 138_500, new LedgerContext { Seat = "ON_FOOT", Armistice = "inside" }, second),
            KindLabel(mining, LabelPlaces.Run, Activities.Mining, RunParts.Cost),
            KindLabel(fee, LabelPlaces.Run, Activities.Mining, RunParts.Refining),
            KindLabel(sale, LabelPlaces.Run, Activities.Mining, RunParts.Earning),
        ]);

        var run = Assert.Single(set.Runs);
        Assert.Equal(Activities.Mining, run.Activity);
        Assert.Equal(3, run.Entries.Count);
        Assert.True(run.IsClosed);
        Assert.Equal(At(61), run.WorkEnd);
        Assert.Equal(T0, run.Session);
        Assert.Equal(1_500, run.Costs);
        Assert.Equal(40_000, run.Earnings);
    }

    [Fact]
    public void Runs_TheFirstCostAfterAnEarning_OpensTheNextRunOfTheActivity()
    {
        var cost = new LedgerContext { Seat = "ON_FOOT", Monitored = "inside" };
        var sale = new LedgerContext { Seat = "ON_FOOT", Armistice = "inside" };
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 100_000, cost),
            Balance(At(2), 90_000, cost),
            Balance(At(3), 130_000, sale),
            Balance(At(4), 120_000, cost),
            Balance(At(5), 150_000, sale),
            KindLabel(new LedgerMatch { Credit = false, Seat = "ON_FOOT", Monitored = "inside" }, LabelPlaces.Run, Activities.Trade, RunParts.Cost),
            KindLabel(new LedgerMatch { Credit = true, Seat = "ON_FOOT", Armistice = "inside" }, LabelPlaces.Run, Activities.Trade, RunParts.Earning),
        ]);

        Assert.Equal(2, set.Runs.Count);
        Assert.All(set.Runs, run => Assert.Equal(Activities.Trade, run.Activity));
        Assert.Equal(10_000, set.Runs[0].Costs);
        Assert.Equal(40_000, set.Runs[0].Earnings);
        Assert.Equal(10_000, set.Runs[1].Costs);
        Assert.Equal(30_000, set.Runs[1].Earnings);
    }

    [Fact]
    public void Runs_AnEarningThatCameAfterTheRunClosed_JoinsItUntilTheNextCost()
    {
        var cost = new LedgerContext { Seat = "ON_FOOT", Monitored = "inside" };
        var sale = new LedgerContext { Seat = "ON_FOOT", Armistice = "inside" };
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 100_000, cost),
            Balance(At(2), 90_000, cost),
            Balance(At(3), 130_000, sale),
            Balance(At(4), 140_000, sale),
            KindLabel(new LedgerMatch { Credit = false, Seat = "ON_FOOT", Monitored = "inside" }, LabelPlaces.Run, Activities.Salvage, RunParts.Cost),
            KindLabel(new LedgerMatch { Credit = true, Seat = "ON_FOOT", Armistice = "inside" }, LabelPlaces.Run, Activities.Salvage, RunParts.Earning),
        ]);

        var run = Assert.Single(set.Runs);
        Assert.Equal(50_000, run.Earnings);
        Assert.Equal(At(4), run.WorkEnd);
    }

    [Fact]
    public void Runs_RunsOfDifferentActivities_CanBeAtWorkAtTheSameTime()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 100_000, new LedgerContext { Seat = "ON_FOOT", Monitored = "inside" }),
            Balance(At(2), 90_000, new LedgerContext { Seat = "ON_FOOT", Monitored = "inside" }),
            Balance(At(3), 80_000, new LedgerContext { Seat = "ON_FOOT", Monitored = "outside" }),
            Balance(At(4), 130_000, new LedgerContext { Seat = "ON_FOOT", Armistice = "inside" }),
            Balance(At(5), 140_000, new LedgerContext { Seat = "ON_FOOT", Armistice = "outside" }),
            KindLabel(new LedgerMatch { Credit = false, Seat = "ON_FOOT", Monitored = "inside" }, LabelPlaces.Run, Activities.Trade, RunParts.Cost),
            KindLabel(new LedgerMatch { Credit = false, Seat = "ON_FOOT", Monitored = "outside" }, LabelPlaces.Run, Activities.Mining, RunParts.Cost),
            KindLabel(new LedgerMatch { Credit = true, Seat = "ON_FOOT", Armistice = "inside" }, LabelPlaces.Run, Activities.Trade, RunParts.Earning),
            KindLabel(new LedgerMatch { Credit = true, Seat = "ON_FOOT", Armistice = "outside" }, LabelPlaces.Run, Activities.Mining, RunParts.Earning),
        ]);

        Assert.Equal(2, set.Runs.Count);
        Assert.Equal([Activities.Trade, Activities.Mining], set.Runs.Select(run => run.Activity));
        Assert.Equal(40_000, set.Runs[0].Earnings - set.Runs[0].Costs);
        Assert.Equal(0, set.Runs[1].Earnings - set.Runs[1].Costs);
    }

    [Fact]
    public void Labels_ALabelForAnEntry_BeatsTheRules()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 1000, InFlight),
            Balance(At(2), 6000, InFlight),
            EntryLabel(At(2), 5000, LabelPlaces.Apart),
        ]);

        Assert.Empty(set.Runs);
        Assert.Equal(EntryPlace.Apart, Assert.Single(set.Apart).Place);
    }

    [Fact]
    public void Labels_ALabelForAKind_DoesNotOverrideTheRules()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 1000, InFlight),
            Balance(At(2), 6000, InFlight),
            KindLabel(new LedgerMatch { Credit = true, Seat = "SEATED", Role = "PILOT", Landed = false }, LabelPlaces.Apart),
        ]);

        Assert.Single(set.Runs);
        Assert.Empty(set.Apart);
    }

    [Fact]
    public void Labels_ALabelForAKind_PlacesWhatTheRulesCantAnywhereInTheHistory()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 100_000, OnFoot),
            Balance(At(2), 99_000, OnFoot),
            Balance(At(3), 98_000, OnFoot),
            KindLabel(PurchaseOnFoot, LabelPlaces.Apart),
        ]);

        Assert.Equal(2, set.Apart.Count);
        Assert.Empty(set.Unplaced);
    }

    [Fact]
    public void Labels_TheNewestAnswerWins()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 100_000, OnFoot),
            Balance(At(2), 99_000, OnFoot),
            KindLabel(PurchaseOnFoot, LabelPlaces.Apart, minute: 100),
            KindLabel(PurchaseOnFoot, LabelPlaces.Running, cost: RunningCosts.Repair, minute: 101),
        ]);

        Assert.Empty(set.Apart);
        Assert.Equal(RunningCosts.Repair, Assert.Single(set.RunningCosts).CostKind);
    }

    [Fact]
    public void Labels_ARunningCostPaidOnFoot_IsKeptAgainstTheLastShipPiloted()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 100_000, InFlight),
            Balance(At(2), 99_000, OnFoot),
            KindLabel(PurchaseOnFoot, LabelPlaces.Running, cost: RunningCosts.Ammunition),
        ]);

        var cost = Assert.Single(set.RunningCosts);
        Assert.Equal("AEGS_Example", cost.Ship);
        Assert.Equal(RunningCosts.Ammunition, cost.CostKind);
    }

    [Fact]
    public void Labels_ARunningCostOnFootBeforeAnyPiloting_IsKeptAgainstNoShip()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 100_000, OnFoot),
            Balance(At(2), 99_000, OnFoot),
            KindLabel(PurchaseOnFoot, LabelPlaces.Running, cost: RunningCosts.Repair),
        ]);

        Assert.Null(Assert.Single(set.RunningCosts).Ship);
    }

    [Fact]
    public void Labels_ALabelForAnEntryThatNoLoadFinds_IsNotAppliedAndIsCounted()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 100_000, OnFoot),
            Balance(At(2), 99_000, OnFoot),
            EntryLabel(At(2), -999, LabelPlaces.Apart),
            EntryLabel(At(2), -1000, LabelPlaces.Apart),
        ]);

        Assert.Equal(1, set.LabelsNotFound);
        Assert.Single(set.Apart);
    }

    [Fact]
    public void Labels_ALabelThatPlacesNothing_LeavesTheEntryUnplaced()
    {
        var set = LedgerRuns.Derive(
        [
            .. Session(),
            Balance(At(1), 100_000, OnFoot),
            Balance(At(2), 99_000, OnFoot),
            KindLabel(PurchaseOnFoot, LabelPlaces.Run, activity: "farming", part: RunParts.Cost),
        ]);

        Assert.Single(set.Unplaced);
        Assert.Empty(set.Runs);
    }

    [Fact]
    public void Runs_AChangedLabel_RecomputesTheWholeHistory()
    {
        List<LedgerRecord> history =
        [
            .. Session(),
            Balance(At(1), 100_000, OnFoot),
            Balance(At(2), 99_000, OnFoot),
        ];

        var before = LedgerRuns.Derive(history);
        history.Add(KindLabel(PurchaseOnFoot, LabelPlaces.Apart));
        var after = LedgerRuns.Derive(history);

        Assert.Single(before.Unplaced);
        Assert.Single(after.Apart);
    }

    [Fact]
    public void Labels_ALabelRecordWrittenToTheFile_IsReadBackAndApplied()
    {
        var label = KindLabel(PurchaseOnFoot, LabelPlaces.Run, Activities.Trade, RunParts.Cost);
        var bytes = LedgerFile.Line(label);

        var read = Assert.Single(LedgerFile.Parse(bytes).Records);

        Assert.Equal(LabelFor.Kind, read.For);
        Assert.Equal(PurchaseOnFoot.Seat, read.Match?.Seat);
        Assert.False(read.Match?.Credit);
        Assert.Equal(Activities.Trade, read.Activity);
        Assert.DoesNotContain("\"game\"", System.Text.Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void Labels_AnEntryLabelWrittenToTheFile_KeepsTheEntrysTimeAndAmount()
    {
        var bytes = LedgerFile.Line(EntryLabel(At(2), -1000, LabelPlaces.Apart));

        var read = Assert.Single(LedgerFile.Parse(bytes).Records);

        Assert.Equal(At(2), read.Entry);
        Assert.Equal(-1000, read.Amount);
    }
}
