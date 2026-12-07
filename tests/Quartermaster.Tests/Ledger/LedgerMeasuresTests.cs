using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

/// <summary>The records are made up, and each figure is worked out by hand in the test.</summary>
public class LedgerMeasuresTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly LedgerContext InFlight = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = false };
    private static readonly LedgerContext OnThePad = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = true, Armistice = "inside" };
    private static readonly LedgerContext OnFoot = new() { Seat = "ON_FOOT" };

    private static DateTimeOffset At(int minutes, int seconds = 0) => T0.AddMinutes(minutes).AddSeconds(seconds);

    /// <summary>A session that joins and is in the universe at the given time.</summary>
    private static List<LedgerRecord> Session(DateTimeOffset start) =>
    [
        new() { Kind = LedgerKinds.SessionStart, Time = start, Session = start },
        new() { Kind = LedgerKinds.SessionInGame, Time = start, Session = start },
    ];

    private static LedgerRecord Balance(DateTimeOffset time, long value, LedgerContext? at = null, DateTimeOffset? session = null) =>
        new() { Kind = LedgerKinds.Balance, Time = time, Value = value, At = at, Session = session ?? T0 };

    private static LedgerRecord Mark(DateTimeOffset time, string state, string title, string? issuer = "Guild A") =>
        new() { Kind = LedgerKinds.Contract, Time = time, State = state, Title = title, Issuer = issuer, Session = T0 };

    private static LedgerRecord Landing(DateTimeOffset time, bool landed) =>
        new() { Kind = LedgerKinds.Landing, Time = time, Session = T0, At = landed ? OnThePad : InFlight };

    private static MoneyReport Report(IReadOnlyList<LedgerRecord> records) => LedgerMeasures.Report(records, TimeZoneInfo.Utc);

    private static GroupFigure Group(IReadOnlyList<GroupFigure> groups, string name) => Assert.Single(groups, group => group.Name == name);

    [Fact]
    public void Report_OneContractInAnHour_IsItsProfitPerHour()
    {
        var report = Report([.. Session(T0), Balance(T0, 1_000, InFlight), Balance(At(60), 51_000, InFlight)]);

        var run = Assert.Single(report.Runs);
        Assert.Equal(1, run.Hours, 9);
        Assert.Equal(50_000, run.Profit);
        Assert.Equal(50_000, run.Rate);
        Assert.Equal("AEGS_Example", run.Ship);
        var all = report.Periods[0];
        Assert.Equal(LedgerMeasures.AllTime, all.Period);
        var activity = Assert.Single(all.ByActivity);
        Assert.Equal((Activities.Contract, 1, 50_000L, 1d, (double?)50_000d), (activity.Name, activity.Runs, activity.Profit, activity.Hours, activity.Rate));
        Assert.Equal([50_000d], activity.RunRates);
        Assert.Null(activity.Spread);
    }

    [Fact]
    public void Report_ARunningCostAtTheStopAfterTheRun_CountsAgainstIt()
    {
        var report = Report(
        [
            .. Session(T0),
            Balance(T0, 1_000, InFlight),
            Balance(At(60), 51_000, InFlight),
            Landing(At(65), landed: true),
            Balance(At(66), 50_400, OnThePad),
        ]);

        var run = Assert.Single(report.Runs);
        Assert.Equal(600, run.RunningCosts);
        Assert.Equal(49_400, run.Profit);
        Assert.Equal(49_400, run.Rate);
        Assert.Equal(0, report.RunningCostsOutsideRuns);
    }

    [Fact]
    public void Report_ARunningCostAfterTheShipHasDeparted_CountsAgainstNoRun()
    {
        var report = Report(
        [
            .. Session(T0),
            Balance(T0, 1_000, InFlight),
            Balance(At(60), 51_000, InFlight),
            Landing(At(65), landed: true),
            Landing(At(65, 30), landed: false),
            Balance(At(66), 50_400, OnThePad),
        ]);

        Assert.Equal(0, Assert.Single(report.Runs).RunningCosts);
        Assert.Equal(600, report.RunningCostsOutsideRuns);
    }

    [Fact]
    public void Report_ARunningCostWithNoLandingRecorded_CountsAgainstNoRun()
    {
        var report = Report([.. Session(T0), Balance(T0, 1_000, InFlight), Balance(At(60), 51_000, InFlight), Balance(At(66), 50_400, OnThePad)]);

        Assert.Equal(600, report.RunningCostsOutsideRuns);
    }

    [Fact]
    public void Report_ARunningCostDuringARun_IsSharedEquallyBetweenTheRunsAtWork()
    {
        var report = Report(
        [
            .. Session(T0),
            Mark(T0, ContractStates.Tracked, "First"),
            Mark(T0, ContractStates.Tracked, "Second", "Guild B"),
            Balance(T0, 100_000, OnFoot),
            Balance(At(10), 99_000, OnThePad),
            Mark(At(30), "completed", "First"),
            Balance(At(30), 109_000, OnFoot),
            Mark(At(60), "completed", "Second", "Guild B"),
            Balance(At(60), 139_000, OnFoot),
        ]);

        // The 1,000 paid at ten minutes falls in both runs: 500 each. Each run's reward is its 10,000 and 30,000 less that.
        Assert.Equal(2, report.Runs.Count);
        Assert.Equal([500L, 500L], report.Runs.Select(run => run.RunningCosts));
        Assert.Equal([10_000L - 500, 30_000L - 500], report.Runs.Select(run => run.Profit));
    }

    [Fact]
    public void Report_AKillWhileTwoRunsWork_CountsOnceInTheRunThatStartedFirst()
    {
        var report = Report(
        [
            .. Session(T0),
            Mark(T0, ContractStates.Tracked, "First"),
            Balance(T0, 100_000, OnFoot),
            Mark(At(5), ContractStates.Tracked, "Second", "Guild B"),
            new() { Kind = LedgerKinds.Kill, Time = At(10), Session = T0, ShipClass = "DRAK_Cutlass_Black" },
            Mark(At(30), "completed", "First"),
            Balance(At(30), 110_000, OnFoot),
            Mark(At(60), "completed", "Second", "Guild B"),
            Balance(At(60), 140_000, OnFoot),
            new() { Kind = LedgerKinds.Kill, Time = At(90), Session = T0, ShipClass = "DRAK_Cutlass_Black" },
        ]);

        // The kill at ten minutes falls in both runs' work and counts in the first; the one after both counts in neither.
        Assert.Equal([1, 0], report.Runs.OrderBy(run => run.Run.Start).Select(run => run.Kills));
    }

    [Fact]
    public void Report_ARunningCostThreeRunsShare_IsSplitInWholeAuecThatAddBackToIt()
    {
        var report = Report(
        [
            .. Session(T0),
            Mark(T0, ContractStates.Tracked, "First"),
            Mark(T0, ContractStates.Tracked, "Second"),
            Mark(T0, ContractStates.Tracked, "Third"),
            Balance(T0, 100_000, OnFoot),
            Balance(At(10), 99_900, OnThePad),
            Mark(At(30), "completed", "First"),
            Balance(At(30), 109_900, OnFoot),
            Mark(At(40), "completed", "Second"),
            Balance(At(40), 119_900, OnFoot),
            Mark(At(60), "completed", "Third"),
            Balance(At(60), 129_900, OnFoot),
            Landing(At(65), landed: true),
            Balance(At(66), 129_850, OnThePad),
        ]);

        // The 100 paid at ten minutes falls in all three runs: 33 each, and the aUEC left over to the first.
        Assert.Equal([34L, 33L, 33L + 50], report.Runs.Select(run => run.RunningCosts));
        var ship = Assert.Single(report.CostPeriods[0].Ships);
        Assert.Equal(150, ship.Total);
        Assert.Equal(ship.Total, ship.AgainstRuns + ship.OutsideRuns);
        Assert.Equal(ship.Total, report.Runs.Sum(run => run.RunningCosts) + report.RunningCostsOutsideRuns);
    }

    [Fact]
    public void Share_ARemainder_GoesOneEachToTheFirst()
    {
        Assert.Equal([34L, 33L, 33L], Enumerable.Range(0, 3).Select(position => LedgerMeasures.Share(100, 3, position)));
        Assert.Equal([3L, 3L, 2L, 2L], Enumerable.Range(0, 4).Select(position => LedgerMeasures.Share(10, 4, position)));
    }

    [Fact]
    public void Report_TimeTwoRunsShare_IsGivenEquallyAndCountsOnce()
    {
        var report = Report(
        [
            .. Session(T0),
            Mark(T0, ContractStates.Tracked, "First"),
            Mark(T0, ContractStates.Tracked, "Second", "Guild B"),
            Balance(T0, 100_000, OnFoot),
            Mark(At(30), "completed", "First"),
            Balance(At(30), 110_000, OnFoot),
            Mark(At(60), "completed", "Second", "Guild B"),
            Balance(At(60), 140_000, OnFoot),
        ]);

        // 0 to 30 minutes is shared: 0.25 hours each. 30 to 60 is the second's alone: 0.5 hours more.
        Assert.Equal([0.25, 0.75], report.Runs.Select(run => run.Hours));
        Assert.Equal([40_000d, 40_000d], report.Runs.Select(run => run.Rate!.Value));
        Assert.Equal(1.0, report.Runs.Sum(run => run.Hours), 9);
    }

    [Fact]
    public void Report_ARunThatSpansSessions_CountsOnlyTheTimePlayed()
    {
        var second = At(60);
        var mining = new LedgerMatch { Credit = false, Seat = "ON_FOOT" };
        var fee = new LedgerMatch { Credit = false, Seat = "ON_FOOT", Armistice = "inside" };
        var sale = new LedgerMatch { Credit = true, Seat = "ON_FOOT", Armistice = "inside" };
        var inside = new LedgerContext { Seat = "ON_FOOT", Armistice = "inside" };
        var report = Report(
        [
            .. Session(T0),
            Balance(T0, 100_000, OnFoot),
            Balance(At(5), 99_000, OnFoot),
            new LedgerRecord { Kind = LedgerKinds.SessionEnd, Time = At(10), Session = T0, How = SessionEnds.Left },
            .. Session(second),
            Balance(At(65), 98_500, inside, second),
            Balance(At(66), 138_500, inside, second),
            new LedgerRecord { Kind = LedgerKinds.SessionEnd, Time = At(70), Session = second, How = SessionEnds.Left },
            new LedgerRecord { Kind = LedgerKinds.Label, Time = At(100), For = LabelFor.Kind, Match = mining, Place = LabelPlaces.Run, Activity = Activities.Mining, Part = RunParts.Cost },
            new LedgerRecord { Kind = LedgerKinds.Label, Time = At(100), For = LabelFor.Kind, Match = fee, Place = LabelPlaces.Run, Activity = Activities.Mining, Part = RunParts.Refining },
            new LedgerRecord { Kind = LedgerKinds.Label, Time = At(100), For = LabelFor.Kind, Match = sale, Place = LabelPlaces.Run, Activity = Activities.Mining, Part = RunParts.Earning },
        ]);

        // The work runs from the first session's start to the fee at 65 minutes: 10 minutes in the first session
        // and 5 in the second, 0.25 hours.
        var run = Assert.Single(report.Runs);
        Assert.Equal(0.25, run.Hours, 9);
        Assert.Equal(38_500, run.Profit);
        Assert.Equal(154_000, run.Rate!.Value, 6);
    }

    [Fact]
    public void Report_ARunOfLessThanAMinute_HasNoRateButCountsInThePooledRate()
    {
        var report = Report([.. Session(T0), Balance(T0, 1_000, InFlight), Balance(T0.AddSeconds(30), 6_000, InFlight)]);

        var run = Assert.Single(report.Runs);
        Assert.Null(run.Rate);
        var group = Assert.Single(report.Periods[0].ByActivity);
        Assert.Empty(group.RunRates);
        Assert.Equal(5_000 / (30d / 3600), group.Rate!.Value, 6);
    }

    [Fact]
    public void Report_FourRuns_GiveTheMedianAndTheQuartilesOfTheirRates()
    {
        var report = Report(
        [
            .. Session(T0),
            Balance(T0, 0, InFlight),
            Balance(At(60), 10_000, InFlight),
            Balance(At(120), 30_000, InFlight),
            Balance(At(180), 60_000, InFlight),
            Balance(At(240), 100_000, InFlight),
        ]);

        // Rewards of 10,000, 20,000, 30,000 and 40,000, each over an hour.
        var activity = Assert.Single(report.Periods[0].ByActivity);
        Assert.Equal(4, activity.Runs);
        Assert.Equal([10_000d, 20_000d, 30_000d, 40_000d], activity.RunRates);
        Assert.Equal(new Spread(25_000, 17_500, 32_500), activity.Spread);
        Assert.Equal(25_000, activity.Rate);
    }

    [Fact]
    public void Report_ByFaction_NamesTheGamesIssuerAndCountsRunsWithNoneAsUnknown()
    {
        var report = Report(
        [
            .. Session(T0),
            Mark(T0, ContractStates.Tracked, "First"),
            Balance(T0, 0, OnFoot),
            Mark(At(60), "completed", "First", "Guild A"),
            Balance(At(60), 20_000, OnFoot),
            Mark(At(120), "completed", "Second", issuer: null),
            Balance(At(120), 30_000, OnFoot),
            Balance(At(180), 40_000, InFlight),
        ]);

        var factions = report.Periods[0].ByFaction;
        Assert.Equal(["Guild A", LedgerMeasures.FactionUnknown], factions.Select(group => group.Name));
        Assert.Equal(20_000, Group(factions, "Guild A").Profit);
        Assert.Equal(2, Group(factions, LedgerMeasures.FactionUnknown).Runs);
        Assert.Equal(3, Group(report.Periods[0].ByActivity, Activities.Contract).Runs);
    }

    [Fact]
    public void Report_ByDifficulty_NamesTheDefinitionsDifficultyAndCountsRunsWithNoneAsUnknown()
    {
        var report = Report(
        [
            .. Session(T0),
            Balance(T0, 0, OnFoot),
            Mark(At(60), "completed", "First") with { Definition = "BountyHunter_KillShip_VeryHard" },
            Balance(At(60), 20_000, OnFoot),
            Mark(At(120), "completed", "Second"),
            Balance(At(120), 30_000, OnFoot),
        ]);

        var difficulties = report.Periods[0].ByDifficulty;
        Assert.Equal([LedgerMeasures.DifficultyUnknown, "very_hard"], difficulties.Select(group => group.Name));
        Assert.Equal(20_000, Group(difficulties, "very_hard").Profit);
        Assert.Equal(10_000, Group(difficulties, LedgerMeasures.DifficultyUnknown).Profit);
    }

    [Fact]
    public void Report_ARunNobodyPiloted_IsUnderNoShip()
    {
        var report = Report([.. Session(T0), Balance(T0, 0, OnFoot), Mark(At(60), "completed", "First"), Balance(At(60), 20_000, OnFoot)]);

        Assert.Null(Assert.Single(report.Runs).Ship);
        Assert.Equal([LedgerMeasures.NoShip], report.Periods[0].ByShip.Select(group => group.Name));
    }

    [Fact]
    public void Report_TheShipPilotedLongestInTheWork_IsTheRunsShip()
    {
        var other = new LedgerContext { Seat = "SEATED", Role = "PILOT", Ship = "ORIG_Other", Landed = false };
        var report = Report(
        [
            .. Session(T0),
            Balance(T0, 0, other),
            Balance(At(20), 0, InFlight),
            Balance(At(60), 20_000, InFlight),
        ]);

        // Twenty minutes in one ship, forty in the other.
        Assert.Equal("AEGS_Example", Assert.Single(report.Runs).Ship);
    }

    [Fact]
    public void Report_RunsInTwoMonths_AreCutByTheMonthOfTheirLastEarning()
    {
        var february = T0.AddDays(40);
        var report = Report(
        [
            .. Session(T0),
            Balance(T0, 0, InFlight),
            Balance(At(60), 10_000, InFlight),
            .. Session(february),
            Balance(february, 10_000, InFlight, february),
            Balance(february.AddMinutes(60), 40_000, InFlight, february),
        ]);

        Assert.Equal([LedgerMeasures.AllTime, "2026-01", "2026-02"], report.Periods.Select(period => period.Period));
        Assert.Equal(10_000, Assert.Single(report.Periods[1].ByActivity).Profit);
        Assert.Equal(30_000, Assert.Single(report.Periods[2].ByActivity).Profit);
        Assert.Equal(40_000, Assert.Single(report.Periods[0].ByActivity).Profit);
    }

    [Fact]
    public void Report_TheMonthIsTheOneInThePcsLocalTime()
    {
        var late = new DateTimeOffset(2026, 1, 31, 23, 30, 0, TimeSpan.Zero);
        List<LedgerRecord> records =
        [
            .. Session(late.AddMinutes(-60)),
            Balance(late.AddMinutes(-60), 0, InFlight, late.AddMinutes(-60)),
            Balance(late, 10_000, InFlight, late.AddMinutes(-60)),
        ];

        var plusTwo = TimeZoneInfo.CreateCustomTimeZone("plus-two", TimeSpan.FromHours(2), "plus two", "plus two");

        Assert.Equal("2026-01", LedgerMeasures.Report(records, TimeZoneInfo.Utc).Periods[1].Period);
        Assert.Equal("2026-02", LedgerMeasures.Report(records, plusTwo).Periods[1].Period);
    }

    [Fact]
    public void Report_SpendingAndIncomeKeptApart_AreTotalledAndInNoRun()
    {
        var apart = new LedgerMatch { Credit = false, Seat = "ON_FOOT" };
        var received = new LedgerMatch { Credit = true, Seat = "ON_FOOT" };
        var report = Report(
        [
            .. Session(T0),
            Balance(T0, 100_000, OnFoot),
            Balance(At(1), 90_000, OnFoot),
            Balance(At(2), 85_000, OnFoot),
            Balance(At(3), 87_000, OnFoot),
            new LedgerRecord { Kind = LedgerKinds.Label, Time = At(100), For = LabelFor.Kind, Match = apart, Place = LabelPlaces.Apart },
            new LedgerRecord { Kind = LedgerKinds.Label, Time = At(100), For = LabelFor.Kind, Match = received, Place = LabelPlaces.Apart },
        ]);

        Assert.Equal(15_000, report.ApartSpent);
        Assert.Equal(2_000, report.ApartReceived);
        Assert.Empty(report.Runs);
    }

    [Fact]
    public void Report_AnOpenRun_IsInNoFigure()
    {
        var cost = new LedgerMatch { Credit = false, Seat = "ON_FOOT" };
        var report = Report(
        [
            .. Session(T0),
            Balance(T0, 100_000, OnFoot),
            Balance(At(1), 90_000, OnFoot),
            new LedgerRecord { Kind = LedgerKinds.Label, Time = At(100), For = LabelFor.Kind, Match = cost, Place = LabelPlaces.Run, Activity = Activities.Contract, Part = RunParts.Cost },
        ]);

        Assert.Empty(report.Runs);
        Assert.Empty(report.Periods[0].ByActivity);
    }

    [Fact]
    public void Report_NoRecords_IsEmpty()
    {
        var report = Report([]);

        Assert.Empty(report.Runs);
        var all = Assert.Single(report.Periods);
        Assert.Empty(all.ByActivity);
        Assert.Equal(0, report.ApartSpent);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0.5, 2.5)]
    [InlineData(1, 4)]
    [InlineData(0.25, 1.75)]
    public void Quantile_InterpolatesBetweenTheNearestTwoValues(double fraction, double expected) =>
        Assert.Equal(expected, LedgerMeasures.Quantile([1, 2, 3, 4], fraction), 9);
}
