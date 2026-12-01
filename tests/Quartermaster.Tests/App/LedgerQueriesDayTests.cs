using Quartermaster.App;
using Quartermaster.Ledger;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.App;

/// <summary>
/// The tools that take a period, over <c>today</c> and <c>yesterday</c>, on made-up records that cross midnight in the
/// PC's local time, two hours ahead of UTC: the second run and the second repair fall on the 10th there, though on the
/// 9th in UTC.
/// </summary>
public sealed class LedgerQueriesDayTests
{
    private static readonly TimeZoneInfo Ahead = TimeZoneInfo.CreateCustomTimeZone("Made-Up +2", TimeSpan.FromHours(2), "Made-Up +2", "Made-Up +2");

    /// <summary>21:00 on the 9th in local time.</summary>
    private static readonly DateTimeOffset T0 = new(2026, 11, 9, 19, 0, 0, TimeSpan.Zero);

    /// <summary>08:00 on the 10th in local time.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 10, 6, 0, 0, TimeSpan.Zero);

    private static readonly LedgerContext InFlight = new() { Seat = "SEATED", Role = "PILOT", Ship = "DRAK_Cutlass_Black", Landed = false };

    private static readonly List<LedgerRecord> Records =
    [
        new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0 },
        new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
        Contract(0, "1", ContractStates.Tracked),
        Balance(0, 1_000),
        Balance(150, 6_000),       // 23:30 local on the 9th
        Contract(150, "1", "completed"),
        Balance(155, 5_500),       // a repair at 23:35 local on the 9th
        Contract(160, "2", ContractStates.Tracked),
        Balance(210, 8_000),       // 00:30 local on the 10th, 22:30 UTC on the 9th
        Contract(210, "2", "completed"),
        Balance(225, 7_700),       // a repair at 00:45 local on the 10th
        Repair(155, -500),
        Repair(225, -300),         // at 01:00 local on the 10th, which ends the time flown
    ];

    private readonly LedgerQueries _queries = Queries(Ahead);

    [Fact]
    public async Task Earnings_TodayAndYesterday_FollowTheLocalMidnight()
    {
        var today = await _queries.EarningsAsync(new LedgerPeriod(LedgerPeriod.Today), EarningsBy.Activity, TestContext.Current.CancellationToken);
        var yesterday = await _queries.EarningsAsync(new LedgerPeriod(LedgerPeriod.Yesterday), EarningsBy.Activity, TestContext.Current.CancellationToken);

        Assert.Equal(("today (2026-11-10)", "1", "2,500"), (today.Period, today.TotalRuns, today.TotalProfit));
        Assert.Equal(("yesterday (2026-11-09)", "1", "5,000"), (yesterday.Period, yesterday.TotalRuns, yesterday.TotalProfit));
    }

    [Fact]
    public async Task Earnings_TodayInUtc_HasNoRun()
    {
        var today = await Queries(TimeZoneInfo.Utc).EarningsAsync(new LedgerPeriod(LedgerPeriod.Today), EarningsBy.Activity, TestContext.Current.CancellationToken);
        var yesterday = await Queries(TimeZoneInfo.Utc).EarningsAsync(new LedgerPeriod(LedgerPeriod.Yesterday), EarningsBy.Activity, TestContext.Current.CancellationToken);

        Assert.Equal(LedgerQueries.NoRunNote, today.Note);
        Assert.Equal("2", yesterday.TotalRuns);
    }

    [Fact]
    public async Task RunningCosts_TodayAndYesterday_CutTheCostsAndTheHoursFlownAtTheLocalMidnight()
    {
        var today = await _queries.RunningCostsAsync(new LedgerPeriod(LedgerPeriod.Today), TestContext.Current.CancellationToken);
        var yesterday = await _queries.RunningCostsAsync(new LedgerPeriod(LedgerPeriod.Yesterday), TestContext.Current.CancellationToken);

        var todayShip = Assert.Single(today.Ships);
        var yesterdayShip = Assert.Single(yesterday.Ships);
        Assert.Equal(("today (2026-11-10)", "300", "1.0"), (today.Period, todayShip.Total, todayShip.HoursFlown));
        Assert.Equal(("yesterday (2026-11-09)", "500", "3.0"), (yesterday.Period, yesterdayShip.Total, yesterdayShip.HoursFlown));
    }

    [Fact]
    public async Task CostsByStop_TodayAndYesterday_FollowTheLocalMidnight()
    {
        var today = await _queries.CostsByStopAsync(new LedgerPeriod(LedgerPeriod.Today), "any", null, TestContext.Current.CancellationToken);
        var yesterday = await _queries.CostsByStopAsync(new LedgerPeriod(LedgerPeriod.Yesterday), "any", null, TestContext.Current.CancellationToken);

        Assert.Equal(("today (2026-11-10)", "300", "2026-11-10"), (today.Period, today.TotalPaid, Assert.Single(today.Stops).Last));
        Assert.Equal(("yesterday (2026-11-09)", "500", "2026-11-09"), (yesterday.Period, yesterday.TotalPaid, Assert.Single(yesterday.Stops).Last));
    }

    [Fact]
    public async Task EarningsByPlace_TodayAndYesterday_FollowTheLocalMidnight()
    {
        var today = await _queries.EarningsByPlaceAsync(new LedgerPeriod(LedgerPeriod.Today), byBody: false, null, TestContext.Current.CancellationToken);
        var yesterday = await _queries.EarningsByPlaceAsync(new LedgerPeriod(LedgerPeriod.Yesterday), byBody: false, null, TestContext.Current.CancellationToken);

        Assert.Equal(("today (2026-11-10)", "2,500"), (today.Period, Assert.Single(today.Places).Profit));
        Assert.Equal(("yesterday (2026-11-09)", "5,000"), (yesterday.Period, Assert.Single(yesterday.Places).Profit));
    }

    [Fact]
    public async Task AMonth_StillHoldsBothDays()
    {
        var month = await _queries.EarningsAsync(new LedgerPeriod(LedgerPeriod.ThisMonth), EarningsBy.Activity, TestContext.Current.CancellationToken);

        Assert.Equal(("this_month (2026-11)", "2", "7,500"), (month.Period, month.TotalRuns, month.TotalProfit));
    }

    private static LedgerQueries Queries(TimeZoneInfo local) =>
        new(_ => Task.FromResult<IReadOnlyList<LedgerRecord>>(Records), local, new FixedTime(Now), () => new TripNow(null, false, null, null, null, null));

    private static LedgerRecord Balance(double minutes, long value) =>
        new() { Kind = LedgerKinds.Balance, Time = T0.AddMinutes(minutes), Value = value, At = InFlight, Session = T0 };

    private static LedgerRecord Contract(double minutes, string id, string state) =>
        new() { Kind = LedgerKinds.Contract, Time = T0.AddMinutes(minutes), State = state, Title = "Made-up title", Issuer = "Crusader Security", Contract = "contract-" + id, At = InFlight, Session = T0 };

    /// <summary>The player's label of the entry at <paramref name="minutes"/> as a repair, given at 01:00 local on the 10th.</summary>
    private static LedgerRecord Repair(double minutes, long amount) =>
        new() { Kind = LedgerKinds.Label, Time = T0.AddMinutes(240), For = "entry", Entry = T0.AddMinutes(minutes), Amount = amount, Place = "running", Cost = RunningCosts.Repair };

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
