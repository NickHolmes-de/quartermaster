using Mags.Calendar;
using Mags.Ledger;
using Mags.Protocol;

namespace Mags.Reports;

/// <summary>
/// The report window's pages (docs/overlay.md "The Report Window"): what <c>mags report</c> prints, by page and for one
/// period, with the same rows <see cref="ReportWriter"/> lays out, so that the window and the console never word a figure
/// differently. The figures are the ones <see cref="LedgerMeasures"/> and <see cref="LedgerLegs"/> worked out; nothing is
/// added up here. A page that would pass the pipe's bound is cut at its last rows (<see cref="Fit"/>).
/// </summary>
internal static class ReportPages
{
    /// <summary>
    /// The months the report has a figure for, a run's, a running cost's or a loss's, newest first, as <c>yyyy-MM</c>.
    /// </summary>
    public static IReadOnlyList<string> Months(MoneyReport report) =>
    [
        .. report.Periods.Select(period => period.Period)
            .Concat(report.CostPeriods.Where(ReportWriter.HasCosts).Select(period => period.Period))
            .Concat(report.LossPeriods.Where(period => period.Ships.Count > 0).Select(period => period.Period))
            .Where(period => period != LedgerMeasures.AllTime)
            .Distinct(StringComparer.Ordinal)
            .OrderDescending(StringComparer.Ordinal),
    ];

    /// <summary>
    /// Every page for <paramref name="period"/>, <see cref="ReportPeriod.AllTime"/> or a month as <c>yyyy-MM</c>, each cut
    /// to fit the pipe's bound. What belongs to no month, the open runs, the totals kept apart and the changes made while
    /// the app was not recording, is on the all-time page alone, and the fuel between stops is over all time on every
    /// period's page, since its figures are not kept by month.
    /// </summary>
    /// <param name="stopName">A stop's name as it is shown, through the store of places (<see cref="App.StopNames"/>).</param>
    public static IReadOnlyList<AppMessage.ReportPage> Of(
        string period,
        MoneyReport report,
        LegReport legs,
        TimeZoneInfo local,
        DateTimeOffset now,
        Func<string, string> stopName) =>
    [
        Fit(Earnings(period, report, local, now)),
        Fit(RunningCosts(period, report)),
        Fit(Losses(period, report)),
        Fit(Fuel(period, legs, local, stopName)),
    ];

    private static AppMessage.ReportPage Earnings(string period, MoneyReport report, TimeZoneInfo local, DateTimeOffset now)
    {
        var allTime = period == LedgerMeasures.AllTime;
        var notes = new List<string>();
        var tables = new List<ReportTable>();
        if (allTime)
        {
            if (report.Unplaced > 0)
            {
                notes.Add(ReportWriter.Plural(report.Unplaced, "entry waits", "entries wait") + " for a label: the tray's \"Label entries\" asks about them.");
            }

            notes.AddRange(ReportWriter.Notes(report));
            notes.AddRange(ReportWriter.OutsideRuns(report));
        }

        if (report.Periods.FirstOrDefault(figures => figures.Period == period) is { ByActivity.Count: > 0 } figures)
        {
            tables.AddRange(ReportWriter.Groups(figures)
                .Where(group => group.Groups.Count > 0)
                .Select(group => Table(group.Title, ReportWriter.GroupRows(group.Groups))));
            tables.Add(Table(
                "The runs behind these figures",
                ReportWriter.RunRows(report.Runs.Where(run => allTime || LocalCalendar.InPeriod(LedgerMeasures.EarnedOn(run, local), period)), local)));
        }
        else
        {
            notes.Add(allTime ? "No run has closed yet, so there is no aUEC per hour to show." : "No run closed in this month.");
        }

        if (allTime && report.OpenRuns.Count > 0)
        {
            tables.Add(Table(ReportWriter.OpenRunsTitle, ReportWriter.OpenRunRows(report, local, now)));
        }

        return new AppMessage.ReportPage(period, ReportPageName.Earnings, notes, tables, 0);
    }

    private static AppMessage.ReportPage RunningCosts(string period, MoneyReport report) =>
        report.CostPeriods.FirstOrDefault(costs => costs.Period == period) is { } costs && ReportWriter.HasCosts(costs)
            ? new AppMessage.ReportPage(period, ReportPageName.RunningCosts, [], [Table("Running costs by ship", ReportWriter.CostRows(costs))], 0)
            : new AppMessage.ReportPage(period, ReportPageName.RunningCosts, ["No running cost was paid in this period."], [], 0);

    private static AppMessage.ReportPage Losses(string period, MoneyReport report) =>
        report.LossPeriods.FirstOrDefault(losses => losses.Period == period) is { Ships.Count: > 0 } losses
            ? new AppMessage.ReportPage(period, ReportPageName.Losses, [], [Table("What losses cost, by ship", ReportWriter.LossRows(losses))], 0)
            : new AppMessage.ReportPage(period, ReportPageName.Losses, ["No ship was lost in this period."], [], 0);

    private static AppMessage.ReportPage Fuel(string period, LegReport legs, TimeZoneInfo local, Func<string, string> stopName)
    {
        var notes = new List<string>();
        var tables = new List<ReportTable>();
        if (period != LedgerMeasures.AllTime)
        {
            notes.Add("The fuel between stops is over all time.");
        }

        if (legs.Legs.Count == 0)
        {
            notes.Add("No leg between two stops has been flown yet.");
        }
        else if (legs.Routes.Count == 0)
        {
            notes.Add("No leg between two named stops counts yet.");
        }
        else
        {
            tables.Add(Table("Fuel between stops, as a share of the tank", ReportWriter.RouteRows(legs, stopName)));
        }

        if (legs.Unnamed.Count > 0)
        {
            tables.Add(Table("Legs with an unnamed stop, in no route's figure", ReportWriter.UnnamedRows(legs, local, stopName)));
        }

        if (legs.Spoiled.Count > 0)
        {
            notes.Add(ReportWriter.Spoiled(legs));
        }

        return new AppMessage.ReportPage(period, ReportPageName.Fuel, notes, tables, 0);
    }

    private static ReportTable Table(string title, List<string[]> rows) => new(title, rows);

    /// <summary>
    /// The page as it is, when it fits the pipe's bound, or cut to the most of its rows, in order, that fit, with how many
    /// it left out, so that a page is never refused by the pipe. The cut is found by halving, so that a long page is
    /// written out a few times, not once for each row.
    /// </summary>
    internal static AppMessage.ReportPage Fit(AppMessage.ReportPage page, int bound = MessageLength.Max)
    {
        if (MessageLength.Of(page) <= bound)
        {
            return page;
        }

        var total = page.Tables.Sum(table => table.Rows.Count);

        // The most rows that fit is in [fits, fails): none always fits, since a page's notes are short.
        var (fits, fails) = (0, total);
        while (fails - fits > 1)
        {
            var middle = fits + ((fails - fits) / 2);
            if (MessageLength.Of(Cut(page, middle, total)) <= bound)
            {
                fits = middle;
            }
            else
            {
                fails = middle;
            }
        }

        return Cut(page, fits, total);
    }

    /// <summary>The page with only its first <paramref name="kept"/> rows, across its tables in order, and no table left empty.</summary>
    private static AppMessage.ReportPage Cut(AppMessage.ReportPage page, int kept, int total)
    {
        var tables = new List<ReportTable>();
        var left = kept;
        foreach (var table in page.Tables)
        {
            var rows = table.Rows.Take(left).ToList();
            left -= rows.Count;

            // A table cut whole is left out, so that no title shows over nothing.
            if (rows.Count > 0)
            {
                tables.Add(table with { Rows = rows });
            }
        }

        return page with { Tables = tables, RowsLeftOut = total - kept };
    }
}
