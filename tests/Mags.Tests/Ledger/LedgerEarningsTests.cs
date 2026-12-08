using Mags.Ledger;

namespace Mags.Tests.Ledger;

/// <summary>The records are made up, and each figure is worked out by hand in the test.</summary>
public sealed class LedgerEarningsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly LedgerContext InFlight = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = false };
    private static readonly LedgerContext OnFoot = new() { Seat = "ON_FOOT" };

    private static DateTimeOffset At(int minutes) => T0.AddMinutes(minutes);

    private static List<LedgerRecord> Session(DateTimeOffset start) =>
    [
        new() { Kind = LedgerKinds.SessionStart, Time = start, Session = start },
        new() { Kind = LedgerKinds.SessionInGame, Time = start, Session = start },
    ];

    private static LedgerRecord Balance(DateTimeOffset time, long value, LedgerContext? at = null, DateTimeOffset? session = null) =>
        new() { Kind = LedgerKinds.Balance, Time = time, Value = value, At = at, Session = session ?? T0 };

    private static LedgerRecord KindLabel(LedgerMatch match, string place, string? activity = null, string? part = null) =>
        new() { Kind = LedgerKinds.Label, Time = At(1), For = LabelFor.Kind, Match = match, Place = place, Activity = activity, Part = part };

    /// <summary>The figures at <paramref name="now"/>, in the session that started at T0 unless another is named.</summary>
    private static EarningsNow Now(IReadOnlyList<LedgerRecord> records, DateTimeOffset now, DateTimeOffset? session = null) =>
        LedgerEarnings.Now(LedgerMeasures.Report(records, TimeZoneInfo.Utc), session ?? T0, now);

    [Fact]
    public void Now_NoSessionInTheRecords_HasNoFigure()
    {
        Assert.Equal(EarningsNow.None, Now([], T0));
    }

    [Fact]
    public void Now_NoSessionGoingOn_HasNoFigureThoughTheLastWasCutShort()
    {
        // A session the ledger holds cut short, as after a crash, is not the one going on.
        List<LedgerRecord> records = [.. Session(T0), Balance(T0, 1_000, InFlight), Balance(At(30), 51_000, InFlight)];

        var earnings = LedgerEarnings.Now(LedgerMeasures.Report(records, TimeZoneInfo.Utc), session: null, At(50));

        Assert.Equal(EarningsNow.None, earnings);
    }

    [Fact]
    public void Now_TimeTheAppWasNotWatching_IsLeftOutOfTheHours()
    {
        List<LedgerRecord> records =
        [
            .. Session(T0),
            Balance(T0, 1_000, InFlight),
            Balance(At(10), 51_000, InFlight),
            new() { Kind = LedgerKinds.AppStop, Time = At(20), Session = T0 },
            new() { Kind = LedgerKinds.AppStart, Time = At(50), Session = T0 },
        ];

        // 50,000 over the 30 watched minutes of the hour.
        Assert.Equal(100_000, Now(records, At(60)).RatePerHour);
    }

    [Fact]
    public void Now_ASessionInItsFirst15Minutes_HasNoRateButItsLastRun()
    {
        var earnings = Now([.. Session(T0), Balance(T0, 1_000, InFlight), Balance(At(10), 51_000, InFlight)], At(14));

        Assert.Null(earnings.RatePerHour);
        Assert.Equal(new LastRunNow(RunActivity.Contract, 50_000), earnings.Last);
    }

    [Fact]
    public void Now_ASessionPast15Minutes_IsItsEntriesOverItsTimeRoundedTo100()
    {
        // 50,000 earned and 1,000 spent on foot, unplaced, over 40 minutes: 73,500 an hour.
        var earnings = Now(
            [.. Session(T0), Balance(T0, 1_000, InFlight), Balance(At(10), 51_000, InFlight), Balance(At(20), 50_000, OnFoot)],
            At(40));

        Assert.Equal(73_500, earnings.RatePerHour);
    }

    [Fact]
    public void Now_SpendingKeptApart_IsLeftOutButIncomeKeptApartCounts()
    {
        List<LedgerRecord> records =
        [
            .. Session(T0),
            Balance(T0, 100_000, OnFoot),
            Balance(At(10), 70_000, OnFoot),
            Balance(At(20), 76_000, OnFoot),
            KindLabel(new LedgerMatch { Credit = false, Seat = "ON_FOOT" }, LabelPlaces.Apart),
            KindLabel(new LedgerMatch { Credit = true, Seat = "ON_FOOT" }, LabelPlaces.Apart),
        ];

        // The 30,000 spent apart is left out; the 6,000 received apart, over half an hour, is 12,000 an hour.
        Assert.Equal(12_000, Now(records, At(30)).RatePerHour);
    }

    [Fact]
    public void Now_ASessionDown_IsARateBelowZero()
    {
        var earnings = Now([.. Session(T0), Balance(T0, 100_000, OnFoot), Balance(At(10), 90_000, OnFoot)], At(60));

        Assert.Equal(-10_000, earnings.RatePerHour);
    }

    [Fact]
    public void Now_AnEarlierSessionsEntries_AreNotThisSessions()
    {
        var second = At(120);
        List<LedgerRecord> records =
        [
            .. Session(T0),
            Balance(T0, 1_000, InFlight),
            Balance(At(10), 51_000, InFlight),
            new() { Kind = LedgerKinds.SessionEnd, Time = At(20), Session = T0, How = "left" },
            .. Session(second),
            Balance(second, 51_000, InFlight, second),
        ];

        var earnings = Now(records, second.AddMinutes(30), second);

        Assert.Equal(0, earnings.RatePerHour);
        Assert.Null(earnings.Last);
    }

    [Fact]
    public void Now_AnOpenRunWithNoEntryInThisSession_IsNotShown()
    {
        var second = At(120);
        List<LedgerRecord> records =
        [
            .. Session(T0),
            Balance(T0, 100_000, OnFoot),
            Balance(At(5), 90_000, OnFoot),
            KindLabel(new LedgerMatch { Credit = false, Seat = "ON_FOOT" }, LabelPlaces.Run, Activities.Trade, RunParts.Cost),
            new() { Kind = LedgerKinds.SessionEnd, Time = At(20), Session = T0, How = "left" },
            .. Session(second),
        ];

        Assert.Null(Now(records, second.AddMinutes(5), second).Open);
    }

    [Fact]
    public void Now_OpenRuns_GiveTheOneStartedLastWithItsCostsAndAge()
    {
        List<LedgerRecord> records =
        [
            .. Session(T0),
            Balance(T0, 100_000, OnFoot),
            Balance(At(5), 90_000, OnFoot),
            KindLabel(new LedgerMatch { Credit = false, Seat = "ON_FOOT" }, LabelPlaces.Run, Activities.Trade, RunParts.Cost),
        ];

        var earnings = Now(records, At(30));

        Assert.Equal(new OpenRunNow(RunActivity.Trade, 10_000, 25), earnings.Open);
        Assert.Null(earnings.Last);
    }
}
