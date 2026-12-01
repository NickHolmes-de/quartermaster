using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

/// <summary>The records are made up, and each figure is worked out by hand in the test.</summary>
public class LedgerRunningCostsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly LedgerContext InFlight = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = false };
    private static readonly LedgerContext OnThePad = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = true, Armistice = "inside" };
    private static readonly LedgerContext Refuelling = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = true, Armistice = "inside", Mode = "REFUEL" };

    private static DateTimeOffset At(int minutes) => T0.AddMinutes(minutes);

    private static List<LedgerRecord> Session(DateTimeOffset start) =>
    [
        new() { Kind = LedgerKinds.SessionStart, Time = start, Session = start },
        new() { Kind = LedgerKinds.SessionInGame, Time = start, Session = start },
    ];

    private static LedgerRecord Balance(DateTimeOffset time, long value, LedgerContext at, DateTimeOffset? session = null) =>
        new() { Kind = LedgerKinds.Balance, Time = time, Value = value, At = at, Session = session ?? T0 };

    private static LedgerRecord Landing(DateTimeOffset time, bool landed) =>
        new() { Kind = LedgerKinds.Landing, Time = time, Session = T0, At = landed ? OnThePad : InFlight };

    private static MoneyReport Report(IReadOnlyList<LedgerRecord> records, TimeZoneInfo? local = null) =>
        LedgerMeasures.Report(records, local ?? TimeZoneInfo.Utc);

    private static ShipCosts Ship(MoneyReport report, string period) =>
        Assert.Single(Assert.Single(report.CostPeriods, item => item.Period == period).Ships);

    [Fact]
    public void Report_ARefuelAfterARun_IsFuelKeptAgainstTheShipAndCountedAgainstTheRun()
    {
        var report = LedgerMeasures.Report(
            [
                .. Session(T0),
                Balance(T0, 1_000, InFlight),
                Balance(At(60), 51_000, InFlight),
                Landing(At(65), landed: true),
                Balance(At(66), 50_400, Refuelling),
            ],
            TimeZoneInfo.Utc);

        var cost = Assert.Single(report.RunningCostFigures);
        Assert.Equal(("AEGS_Example", RunningCostKind.Fuel, 600d), (cost.Ship, cost.Kind, cost.Amount));
        Assert.Same(Assert.Single(report.Runs).Run, Assert.Single(cost.Runs));

        var ship = Ship(report, LedgerMeasures.AllTime);
        Assert.Equal([new KindCost(RunningCostKind.Fuel, 600)], ship.ByKind);
        Assert.Equal((600d, 600d, 0d), (ship.Total, ship.AgainstRuns, ship.OutsideRuns));

        // Flown from the first record to the landing at 65 minutes: 65/60 hours, so 600 / (65/60) per hour.
        Assert.Equal(65d / 60, ship.HoursFlown, 9);
        Assert.Equal(600 / (65d / 60), ship.PerHourFlown!.Value, 6);
        Assert.Equal("2026-01", Assert.Single(report.CostPeriods, item => item.Period != LedgerMeasures.AllTime).Period);
    }

    [Fact]
    public void Report_AnUnnamedKindAfterTheShipHasDeparted_IsUnknownAndOutsideTheRuns()
    {
        var report = Report(
        [
            .. Session(T0),
            Balance(T0, 1_000, InFlight),
            Balance(At(60), 51_000, InFlight),
            Landing(At(65), landed: true),
            Landing(At(65).AddSeconds(30), landed: false),
            Balance(At(66), 50_400, OnThePad),
        ]);

        var cost = Assert.Single(report.RunningCostFigures);
        Assert.Equal(RunningCostKind.Unknown, cost.Kind);
        Assert.Empty(cost.Runs);
        var ship = Ship(report, LedgerMeasures.AllTime);
        Assert.Equal([new KindCost(RunningCostKind.Unknown, 600)], ship.ByKind);
        Assert.Equal((600d, 0d, 600d), (ship.Total, ship.AgainstRuns, ship.OutsideRuns));
    }

    [Fact]
    public void Report_CostsOfSeveralKinds_AreByKindInTheOrderFuelAmmunitionRepairUnknown()
    {
        var session = T0.AddHours(-1);
        var report = Report(
        [
            .. Session(session),
            Balance(T0, 10_000, OnThePad, session),
            Balance(At(1), 9_900, OnThePad, session),
            Balance(At(2), 9_500, Refuelling, session),
            Balance(At(3), 9_000, Refuelling, session),
        ]);

        var ship = Ship(report, LedgerMeasures.AllTime);
        Assert.Equal(
            [new KindCost(RunningCostKind.Fuel, 900), new KindCost(RunningCostKind.Unknown, 100)],
            ship.ByKind);
        Assert.Equal(1_000, ship.Total);
        Assert.Null(ship.PerHourFlown);
    }

    [Fact]
    public void Report_ACostInTheLastMinutesOfAMonth_IsInTheMonthOfThePcsLocalTime()
    {
        var late = new DateTimeOffset(2026, 1, 31, 22, 0, 0, TimeSpan.Zero);
        List<LedgerRecord> records =
        [
            .. Session(late),
            Balance(late, 10_000, OnThePad, late),
            Balance(late.AddMinutes(30), 9_000, OnThePad, late),
        ];
        var plusTwo = TimeZoneInfo.CreateCustomTimeZone("plus-two", TimeSpan.FromHours(2), "plus two", "plus two");

        Assert.Equal(1_000, Ship(Report(records), "2026-01").Total);
        Assert.Equal(1_000, Ship(Report(records, plusTwo), "2026-02").Total);
    }

    [Fact]
    public void Report_FlightAcrossTheEndOfAMonth_IsSplitBetweenTheMonths()
    {
        var before = new DateTimeOffset(2026, 1, 31, 23, 0, 0, TimeSpan.Zero);
        var session = before.AddHours(-1);
        var report = Report(
        [
            .. Session(session),
            Balance(before, 1_000, InFlight, session),
            Balance(before.AddHours(2), 2_000, InFlight, session),
        ]);

        Assert.Equal(2, Ship(report, LedgerMeasures.AllTime).HoursFlown, 9);
        Assert.Equal(1, Ship(report, "2026-01").HoursFlown, 9);
        Assert.Equal(1, Ship(report, "2026-02").HoursFlown, 9);
    }

    [Fact]
    public void Report_NoRunningCosts_HasOnlyTheShipsThatWereFlown()
    {
        var report = Report([.. Session(T0), Balance(T0, 1_000, InFlight), Balance(At(60), 51_000, InFlight)]);

        Assert.Empty(report.RunningCostFigures);
        var ship = Ship(report, LedgerMeasures.AllTime);
        Assert.Equal((0d, 1d), (ship.Total, ship.HoursFlown));
        Assert.Equal(0, ship.PerHourFlown);
    }

    [Fact]
    public void Report_NoRecords_HasNoCostPeriodsButAllTime()
    {
        var report = Report([]);

        Assert.Empty(report.RunningCostFigures);
        Assert.Empty(Assert.Single(report.CostPeriods).Ships);
    }
}
