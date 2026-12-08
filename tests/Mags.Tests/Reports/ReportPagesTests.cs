using Mags.Ledger;
using Mags.Protocol;
using Mags.Reports;

namespace Mags.Tests.Reports;

/// <summary>The report window's pages (docs/overlay.md "The Report Window").</summary>
public sealed class ReportPagesTests
{
    private static readonly DateTimeOffset November = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset December = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly LedgerContext InFlight = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = false };

    // A run that earned 50,000 in each month, each in a session of its own.
    private static readonly IReadOnlyList<LedgerRecord> Records =
    [
        new() { Kind = LedgerKinds.SessionStart, Time = November, Session = November },
        new() { Kind = LedgerKinds.SessionInGame, Time = November, Session = November },
        new() { Kind = LedgerKinds.Balance, Time = November, Value = 1_000, At = InFlight, Session = November },
        new() { Kind = LedgerKinds.Balance, Time = November.AddMinutes(10), Value = 51_000, At = InFlight, Session = November },
        new() { Kind = LedgerKinds.SessionEnd, Time = November.AddMinutes(30), Session = November },
        new() { Kind = LedgerKinds.SessionStart, Time = December, Session = December },
        new() { Kind = LedgerKinds.SessionInGame, Time = December, Session = December },
        new() { Kind = LedgerKinds.Balance, Time = December, Value = 51_000, At = InFlight, Session = December },
        new() { Kind = LedgerKinds.Balance, Time = December.AddMinutes(10), Value = 101_000, At = InFlight, Session = December },
    ];

    private static IReadOnlyList<AppMessage.ReportPage> Pages(string period)
    {
        var report = LedgerMeasures.Report(Records, TimeZoneInfo.Utc);
        return ReportPages.Of(period, report, LedgerLegs.Report(Records), TimeZoneInfo.Utc, December.AddHours(1), stop => stop);
    }

    [Fact]
    public void Months_AreEachMonthWithARun_NewestFirst() =>
        Assert.Equal(["2026-12", "2026-11"], ReportPages.Months(LedgerMeasures.Report(Records, TimeZoneInfo.Utc)));

    [Fact]
    public void Of_AllTime_GivesEachPageInOrder_WithTheRunsBehindTheFigures()
    {
        var pages = Pages(ReportPeriod.AllTime);

        Assert.Equal([ReportPageName.Earnings, ReportPageName.RunningCosts, ReportPageName.Losses, ReportPageName.Fuel], pages.Select(page => page.Page));
        Assert.All(pages, page => Assert.Equal(ReportPeriod.AllTime, page.Period));
        var earnings = pages[0];
        Assert.Contains("By activity", earnings.Tables.Select(table => table.Title));
        Assert.Equal(2, earnings.Tables.Single(table => table.Title == "The runs behind these figures").Rows.Count);
        Assert.Equal(["No running cost was paid in this period."], pages[1].Notes);
        Assert.Equal(["No ship was lost in this period."], pages[2].Notes);
        Assert.DoesNotContain("The fuel between stops is over all time.", pages[3].Notes);
    }

    [Fact]
    public void Of_AMonth_HoldsOnlyItsRuns_AndSaysTheFuelIsOverAllTime()
    {
        var pages = Pages("2026-11");

        var runs = pages[0].Tables.Single(table => table.Title == "The runs behind these figures");
        Assert.StartsWith("2026-11-30", Assert.Single(runs.Rows)[0], StringComparison.Ordinal);
        Assert.Contains("The fuel between stops is over all time.", pages[3].Notes);
    }

    [Fact]
    public void Of_AMonthWithNoRun_SaysSo()
    {
        var earnings = Pages("2025-01")[0];

        Assert.Equal(["No run closed in this month."], earnings.Notes);
        Assert.Empty(earnings.Tables);
    }

    [Fact]
    public void Fit_APageWithinTheBound_IsAsItIs()
    {
        var page = Page(rows: 3);

        Assert.Same(page, ReportPages.Fit(page));
    }

    [Fact]
    public void Fit_APageOverTheBound_KeepsTheMostOfItsFirstRowsThatFit_AndCountsTheRest()
    {
        var page = Page(rows: 100);
        const int Bound = 3_000;

        var fitted = ReportPages.Fit(page, Bound);

        var kept = fitted.Tables.Sum(table => table.Rows.Count);
        Assert.True(MessageLength.Of(fitted) <= Bound);
        Assert.Equal(100, kept + fitted.RowsLeftOut);
        Assert.True(fitted.RowsLeftOut > 0);

        // One more row would not fit, and the rows kept are the first, across the tables in order.
        Assert.True(MessageLength.Of(page with { Tables = [page.Tables[0], page.Tables[1] with { Rows = [.. page.Tables[1].Rows.Take(kept - 50 + 1)] }], RowsLeftOut = 100 - kept - 1 }) > Bound);
        Assert.Equal(page.Tables[0].Rows, fitted.Tables[0].Rows);
        Assert.Equal(page.Tables[1].Rows.Take(kept - 50), fitted.Tables[1].Rows);
    }

    [Fact]
    public void Fit_ATableCutWhole_IsLeftOut()
    {
        var fitted = ReportPages.Fit(Page(rows: 100), bound: 1_000);

        Assert.Equal("First", Assert.Single(fitted.Tables).Title);
        Assert.Equal(100, Assert.Single(fitted.Tables).Rows.Count + fitted.RowsLeftOut);
    }

    /// <summary>A page of two tables, the first with 50 rows and the second with the rest.</summary>
    private static AppMessage.ReportPage Page(int rows)
    {
        var all = Enumerable.Range(0, rows).Select(row => (IReadOnlyList<string>)[$"row {row}", "a cell of some length"]).ToList();
        return new AppMessage.ReportPage(
            ReportPeriod.AllTime,
            ReportPageName.Earnings,
            ["A note."],
            [new ReportTable("First", [.. all.Take(50)]), new ReportTable("Second", [.. all.Skip(50)])],
            0);
    }
}
