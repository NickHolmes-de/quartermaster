using System.Globalization;
using Quartermaster.GameState;
using Quartermaster.Ledger;
using Quartermaster.Text;

namespace Quartermaster.Reports;

/// <summary>
/// Prints the money report as text (docs/app.md "The Console Commands"): aUEC per hour by activity, ship and contract
/// faction with the runs behind each figure, over all time and each month, the running costs, and the fuel between
/// stops. The figures are the ones <see cref="LedgerMeasures"/> and <see cref="LedgerLegs"/> worked out; nothing is
/// added up here. Every text that comes from the game goes
/// through <see cref="ConsoleText.Clean"/> (GAME-13).
/// </summary>
internal static class ReportWriter
{
    private const string Gap = "  ";

    /// <param name="loaded">What reading the ledger found, for the line on how many records were read and set aside.</param>
    /// <param name="local">The PC's time zone, which the times and the months are in.</param>
    /// <param name="now">The time of the report, for the age of an open run.</param>
    /// <param name="legs">The fuel between stops, which <see cref="LedgerLegs"/> worked out.</param>
    /// <param name="stopName">
    /// A stop's name as it is shown: the store of places' name for it, or the name as the ledger keeps it
    /// (<see cref="App.StopNames"/>); null shows every stop as the ledger keeps it.
    /// </param>
    public static void Write(TextWriter output, MoneyReport report, LegReport legs, LedgerLoad loaded, TimeZoneInfo local, DateTimeOffset now, Func<string, string>? stopName = null)
    {
        stopName ??= stop => stop;
        output.WriteLine("Quartermaster report");
        output.WriteLine();
        output.WriteLine(Records(loaded));
        if (report.Unplaced > 0)
        {
            output.WriteLine(Plural(report.Unplaced, "entry waits", "entries wait") + " for a label: run `quartermaster label` to answer.");
        }

        if (report.Unwatched.Count > 0)
        {
            output.WriteLine(
                $"{Plural(report.Unwatched.Count, "change was", "changes were")} made while the app was not recording, {Signed(report.Unwatched.Sum(entry => entry.Amount))} aUEC in all. They are in no run.");
        }

        if (report.LabelsNotFound > 0)
        {
            output.WriteLine($"{Plural(report.LabelsNotFound, "label matches", "labels match")} no entry, and {(report.LabelsNotFound == 1 ? "is" : "are")} not applied.");
        }

        if (report.Runs.Count == 0)
        {
            output.WriteLine();
            output.WriteLine("No run has closed yet, so there is no aUEC per hour to show.");
        }

        foreach (var period in report.Periods.Where(period => period.Period == LedgerMeasures.AllTime || report.Runs.Count > 0))
        {
            WritePeriod(output, period);
        }

        foreach (var period in report.CostPeriods)
        {
            WriteCosts(output, period);
        }

        WriteRuns(output, report, local);
        WriteOpenRuns(output, report, local, now);
        WriteOutsideRuns(output, report);
        WriteLegs(output, legs, local, stopName);
    }

    /// <summary>The fuel between stops by ship and route, then the unnamed legs and the spoiled ones counted by reason.</summary>
    private static void WriteLegs(TextWriter output, LegReport legs, TimeZoneInfo local, Func<string, string> stopName)
    {
        if (legs.Legs.Count == 0)
        {
            return;
        }

        output.WriteLine();
        output.WriteLine("Fuel between stops, as a share of the tank");
        if (legs.Routes.Count == 0)
        {
            output.WriteLine("  No leg between two named stops counts yet.");
        }
        else
        {
            Table(
                output,
                "  ",
                [
                    .. legs.Routes.SelectMany(route => (route.Kinds.Count == 0 ? new KindFigure?[] { null } : route.Kinds.Cast<KindFigure?>()).Select(kind => new[]
                    {
                        ConsoleText.Clean(route.Ship),
                        $"{ConsoleText.Clean(stopName(route.From))} to {ConsoleText.Clean(stopName(route.To))}",
                        kind?.Kind.Name ?? "no fuel reading",
                        Plural(kind?.Legs ?? route.Legs, "leg", "legs"),
                        kind is null ? string.Empty : FuelSpread(kind),
                        route.Versions.Count > 0 ? "flown on " + string.Join(", ", route.Versions.Select(ConsoleText.Clean)) : string.Empty,
                    })),
                ]);
        }

        if (legs.Unnamed.Count > 0)
        {
            output.WriteLine();
            output.WriteLine("Legs with an unnamed stop, in no route's figure");
            Table(
                output,
                "  ",
                [
                    .. legs.Unnamed.Select(leg => new[]
                    {
                        Local(leg.Departure.Time, local),
                        ConsoleText.Clean(leg.Ship ?? LedgerMeasures.NoShip),
                        $"{ConsoleText.Clean(leg.Departure.Name is { } from ? stopName(from) : "unnamed")} to {ConsoleText.Clean(leg.Arrival?.Name is { } to ? stopName(to) : "unnamed")}",
                        string.Join(", ", FuelKinds.All.Where(kind => leg.Used(kind) is not null).Select(kind => $"{kind.Name} {Share(leg.Used(kind)!.Value)}")),
                    }),
                ]);
        }

        if (legs.Spoiled.Count > 0)
        {
            output.WriteLine();
            output.WriteLine("Spoiled legs, in no figure: " + string.Join(", ", legs.Spoiled.Select(item => $"{item.Legs.ToString(CultureInfo.InvariantCulture)} {Spoiler(item.Reason)}")) + ".");
        }
    }

    private static string FuelSpread(KindFigure kind) =>
        kind.Spread is { } spread
            ? $"median {Share(spread.Median)}, quartiles {Share(spread.LowerQuartile)} to {Share(spread.UpperQuartile)}"
            : "legs " + string.Join(", ", kind.Used.Select(Share));

    private static string Spoiler(LegSpoiler reason) => reason switch
    {
        LegSpoiler.RefilledOnTheWay => "refilled on the way",
        LegSpoiler.CutShort => "cut short",
        LegSpoiler.NotWatched => "not watched",
        LegSpoiler.ShipChanged => "with the ship changed",
        LegSpoiler.AsCrew => "as crew",
        _ => "unnamed",
    };

    private static string Share(double fraction) => Decimals.Fixed(fraction * 100, 1) + "%";

    private static string Records(LedgerLoad loaded) =>
        loaded.SetAside == 0
            ? $"Read {Plural(loaded.Records.Count, "record", "records")}."
            : $"Read {Plural(loaded.Records.Count, "record", "records")}; {loaded.SetAside.ToString(CultureInfo.InvariantCulture)} could not be read and {(loaded.SetAside == 1 ? "was" : "were")} set aside.";

    private static void WritePeriod(TextWriter output, PeriodFigures period)
    {
        if (period.ByActivity.Count == 0)
        {
            return;
        }

        output.WriteLine();
        output.WriteLine(period.Period == LedgerMeasures.AllTime ? "aUEC per hour, all time" : $"aUEC per hour, {period.Period}");
        WriteGroups(output, "By activity", period.ByActivity);
        WriteGroups(output, "By ship", period.ByShip);
        WriteGroups(output, "By contract faction", period.ByFaction);
    }

    private static void WriteGroups(TextWriter output, string title, IReadOnlyList<GroupFigure> groups)
    {
        if (groups.Count == 0)
        {
            return;
        }

        output.WriteLine($"  {title}");
        Table(
            output,
            "    ",
            [
                .. groups.Select(group => new[]
                {
                    ConsoleText.Clean(group.Name),
                    Plural(group.Runs, "run", "runs"),
                    Hours(group.Hours),
                    $"{Signed(group.Profit)} aUEC",
                    group.Rate is { } rate ? $"{Whole(rate)} aUEC/h" : "no rate",
                    Spread(group),
                }),
            ]);
    }

    private static void WriteCosts(TextWriter output, CostPeriod period)
    {
        if (period.Ships.Count == 0 || period.Ships.All(ship => ship.Total == 0))
        {
            return;
        }

        output.WriteLine();
        output.WriteLine(period.Period == LedgerMeasures.AllTime ? "Running costs by ship, all time" : $"Running costs by ship, {period.Period}");
        Table(
            output,
            "  ",
            [
                .. period.Ships.Select(ship => new[]
                {
                    ConsoleText.Clean(ship.Ship),
                    $"{Whole(ship.Total)} aUEC",
                    string.Join(", ", ship.ByKind.Select(kind => $"{kind.Kind} {Whole(kind.Amount)}")),
                    Hours(ship.HoursFlown) + " flown",
                    ship.PerHourFlown is { } rate ? $"{Whole(rate)} aUEC/h flown" : "no hours flown",
                    ship.AgainstRuns > 0 ? $"{Whole(ship.AgainstRuns)} against runs" : string.Empty,
                    ship.OutsideRuns > 0 ? $"{Whole(ship.OutsideRuns)} outside runs" : string.Empty,
                }),
            ]);
    }

    private static string Spread(GroupFigure group)
    {
        if (group.Spread is { } spread)
        {
            return $"median {Whole(spread.Median)}, quartiles {Whole(spread.LowerQuartile)} to {Whole(spread.UpperQuartile)}";
        }

        return group.RunRates.Count == 0 ? string.Empty : "runs " + string.Join(", ", group.RunRates.Select(Whole));
    }

    private static void WriteRuns(TextWriter output, MoneyReport report, TimeZoneInfo local)
    {
        if (report.Runs.Count == 0)
        {
            return;
        }

        output.WriteLine();
        output.WriteLine("The runs behind these figures");
        Table(
            output,
            "  ",
            [
                .. report.Runs.Select(figure => new[]
                {
                    Local(figure.Run.Start, local),
                    figure.Run.Activity,
                    ConsoleText.Clean(figure.Ship ?? LedgerMeasures.NoShip),
                    figure.Run.Activity == Activities.Contract ? ConsoleText.Clean(figure.Run.Issuer ?? LedgerMeasures.FactionUnknown) : string.Empty,
                    ConsoleText.Clean(figure.Run.Title),
                    Hours(figure.Hours),
                    $"{Signed(figure.Profit)} aUEC",
                    figure.RunningCosts > 0 ? $"after {Whole(figure.RunningCosts)} running costs" : string.Empty,
                    figure.Rate is { } rate ? $"{Whole(rate)} aUEC/h" : "no rate",
                }),
            ]);
    }

    private static void WriteOpenRuns(TextWriter output, MoneyReport report, TimeZoneInfo local, DateTimeOffset now)
    {
        if (report.OpenRuns.Count == 0)
        {
            return;
        }

        output.WriteLine();
        output.WriteLine("Open runs, with costs and no earning yet, in no figure");
        Table(
            output,
            "  ",
            [
                .. report.OpenRuns.Select(run => new[]
                {
                    Local(run.Entries[0].Entry.Time, local),
                    run.Activity,
                    ConsoleText.Clean(run.Title),
                    $"{Whole(run.Costs)} aUEC of costs so far",
                    $"{Hours((now - run.Entries[0].Entry.Time).TotalHours)} old",
                }),
            ]);
    }

    private static void WriteOutsideRuns(TextWriter output, MoneyReport report)
    {
        if (report.ApartSpent == 0 && report.ApartReceived == 0 && report.RunningCostsOutsideRuns == 0)
        {
            return;
        }

        output.WriteLine();
        if (report.RunningCostsOutsideRuns > 0)
        {
            output.WriteLine($"Running costs outside runs: {Whole(report.RunningCostsOutsideRuns)} aUEC.");
        }

        if (report.ApartSpent != 0 || report.ApartReceived != 0)
        {
            output.WriteLine($"Kept apart from the runs: {Whole(report.ApartSpent)} aUEC spent, {Whole(report.ApartReceived)} aUEC received.");
        }
    }

    private static string Local(DateTimeOffset time, TimeZoneInfo local) =>
        TimeZoneInfo.ConvertTime(time, local).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    internal static string Hours(double hours) => Decimals.Fixed(hours, 1) + " h";

    /// <summary>An amount, in whole aUEC.</summary>
    private static string Whole(long value) => value.ToString("#,##0", CultureInfo.InvariantCulture);

    /// <summary>A rate, rounded to whole aUEC.</summary>
    private static string Whole(double value) => value.ToString("#,##0", CultureInfo.InvariantCulture);

    private static string Signed(long value) => value.ToString("+#,##0;-#,##0;0", CultureInfo.InvariantCulture);

    private static string Plural(int count, string one, string many) =>
        $"{count.ToString(CultureInfo.InvariantCulture)} {(count == 1 ? one : many)}";

    /// <summary>
    /// Rows of cells in columns, each padded to its widest cell. A column with nothing in it, as the faction of a trade, is
    /// left out, so that it leaves no gap. No rows print nothing. A cell's width is its text elements, so that a
    /// combining character does not count as a column of its own; an East Asian wide character still counts as one
    /// (docs/app.md "The Console Commands").
    /// </summary>
    internal static void Table(TextWriter output, string indent, IReadOnlyList<string[]> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }

        var widths = new int[rows.Max(row => row.Length)];
        foreach (var row in rows)
        {
            for (var column = 0; column < row.Length; column++)
            {
                widths[column] = Math.Max(widths[column], Width(row[column]));
            }
        }

        foreach (var row in rows)
        {
            var line = string.Join(
                Gap,
                row.Select((cell, column) => (Cell: cell, Column: column))
                    .Where(item => widths[item.Column] > 0)
                    .Select(item => item.Cell + new string(' ', widths[item.Column] - Width(item.Cell))));
            output.WriteLine(indent + line.TrimEnd());
        }
    }

    /// <summary>The columns a cell takes: its text elements.</summary>
    private static int Width(string cell) => new StringInfo(cell).LengthInTextElements;
}
