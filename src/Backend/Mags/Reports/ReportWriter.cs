using System.Buffers;
using System.Globalization;
using Mags.GameState;
using Mags.Ledger;
using Mags.Text;

namespace Mags.Reports;

/// <summary>
/// Prints the money report as text (docs/app-commands.md "The Console Commands"): aUEC per hour by activity, ship and contract
/// faction with the runs behind each figure, over all time and each month, the running costs, what losses cost, and the fuel between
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
        output.WriteLine("Mags report");
        output.WriteLine();
        output.WriteLine(Records(loaded));
        if (report.Unplaced > 0)
        {
            output.WriteLine(Plural(report.Unplaced, "entry waits", "entries wait") + " for a label: run `mags label` to answer.");
        }

        foreach (var note in Notes(report))
        {
            output.WriteLine(note);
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

        foreach (var period in report.LossPeriods)
        {
            WriteLosses(output, period);
        }

        WriteRuns(output, report, local);
        WriteOpenRuns(output, report, local, now);
        WriteOutsideRuns(output, report);
        WriteLegs(output, legs, local, stopName);
    }

    /// <summary>
    /// The notes on what is in no figure: the changes made while the app was not recording, the contracts that ended within
    /// them, and the labels that match no entry.
    /// </summary>
    internal static IEnumerable<string> Notes(MoneyReport report)
    {
        if (report.Unwatched.Count > 0)
        {
            yield return $"{Plural(report.Unwatched.Count, "change was", "changes were")} made while the app was not recording, {Signed(report.Unwatched.Sum(entry => entry.Amount))} aUEC in all. They are in no run.";
            if (report.Set.EndedUnwatched > 0)
            {
                yield return $"{Plural(report.Set.EndedUnwatched, "contract", "contracts")} ended within them, and {(report.Set.EndedUnwatched == 1 ? "is" : "are")} in no run either.";
            }
        }

        if (report.LabelsNotFound > 0)
        {
            yield return $"{Plural(report.LabelsNotFound, "label matches", "labels match")} no entry, and {(report.LabelsNotFound == 1 ? "is" : "are")} not applied.";
        }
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
            Table(output, "  ", RouteRows(legs, stopName));
        }

        if (legs.Unnamed.Count > 0)
        {
            output.WriteLine();
            output.WriteLine("Legs with an unnamed stop, in no route's figure");
            Table(output, "  ", UnnamedRows(legs, local, stopName));
        }

        if (legs.Spoiled.Count > 0)
        {
            output.WriteLine();
            output.WriteLine(Spoiled(legs));
        }
    }

    /// <summary>Each route's figure for each kind of fuel, or one row for a route with no fuel reading.</summary>
    internal static List<string[]> RouteRows(LegReport legs, Func<string, string> stopName) =>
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
    ];

    /// <summary>Each leg with an unnamed stop, with the fuel it used.</summary>
    internal static List<string[]> UnnamedRows(LegReport legs, TimeZoneInfo local, Func<string, string> stopName) =>
    [
        .. legs.Unnamed.Select(leg => new[]
        {
            Local(leg.Departure.Time, local),
            ConsoleText.Clean(leg.Ship ?? LedgerMeasures.NoShip),
            $"{ConsoleText.Clean(leg.Departure.Name is { } from ? stopName(from) : "unnamed")} to {ConsoleText.Clean(leg.Arrival?.Name is { } to ? stopName(to) : "unnamed")}",
            string.Join(", ", FuelKinds.All.Where(kind => leg.Used(kind) is not null).Select(kind => $"{kind.Name} {Share(leg.Used(kind)!.Value)}")),
        }),
    ];

    /// <summary>The spoiled legs, counted by reason.</summary>
    internal static string Spoiled(LegReport legs) =>
        "Spoiled legs, in no figure: " + string.Join(", ", legs.Spoiled.Select(item => $"{item.Legs.ToString(CultureInfo.InvariantCulture)} {item.Reason.Words}")) + ".";

    private static string FuelSpread(KindFigure kind) =>
        kind.Spread is { } spread
            ? $"median {Share(spread.Median)}, quartiles {Share(spread.LowerQuartile)} to {Share(spread.UpperQuartile)}"
            : "legs " + string.Join(", ", kind.Used.Select(Share));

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
        foreach (var (title, groups) in Groups(period))
        {
            if (groups.Count > 0)
            {
                output.WriteLine($"  {title}");
                Table(output, "    ", GroupRows(groups));
            }
        }
    }

    /// <summary>A period's groups, each with its title, in the order the report shows them.</summary>
    internal static IEnumerable<(string Title, IReadOnlyList<GroupFigure> Groups)> Groups(PeriodFigures period) =>
    [
        ("By activity", period.ByActivity),
        ("By ship", period.ByShip),
        ("By contract faction", period.ByFaction),
        ("By contract difficulty", period.ByDifficulty),
    ];

    /// <summary>Each group's runs, hours, profit, rate and spread.</summary>
    internal static List<string[]> GroupRows(IReadOnlyList<GroupFigure> groups) =>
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
    ];

    private static void WriteCosts(TextWriter output, CostPeriod period)
    {
        if (!HasCosts(period))
        {
            return;
        }

        output.WriteLine();
        output.WriteLine(period.Period == LedgerMeasures.AllTime ? "Running costs by ship, all time" : $"Running costs by ship, {period.Period}");
        Table(output, "  ", CostRows(period));
    }

    /// <summary>Whether a period's running costs show: a ship with a cost in it.</summary>
    internal static bool HasCosts(CostPeriod period) => period.Ships.Any(ship => ship.Total != 0);

    /// <summary>Each ship's running costs in a period, by kind, with its hours flown.</summary>
    internal static List<string[]> CostRows(CostPeriod period) =>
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
    ];

    /// <summary>
    /// The ships' losses in one period, each ship's with its claims' fees, the contracts failed with them and the cost,
    /// a cost with a part not known marked as at least that, so that it is never read as the whole.
    /// </summary>
    private static void WriteLosses(TextWriter output, LossPeriod period)
    {
        if (period.Ships.Count == 0)
        {
            return;
        }

        output.WriteLine();
        output.WriteLine(period.Period == LedgerMeasures.AllTime ? "What losses cost, all time" : $"What losses cost, {period.Period}");
        Table(output, "  ", LossRows(period));
    }

    /// <summary>
    /// Each ship's losses in a period, with its claims' fees, the contracts failed with them and the cost, a cost with a
    /// part not known marked as at least that.
    /// </summary>
    internal static List<string[]> LossRows(LossPeriod period) =>
    [
        .. period.Ships.Select(ship => new[]
        {
            ConsoleText.Clean(ship.Ship),
            Plural(ship.Losses, "loss", "losses"),
            ship.Claims > 0 ? $"claims {Whole(ship.ClaimFees)} aUEC" : "no claim seen",
            Plural(ship.ContractsFailed, "contract failed", "contracts failed"),
            ship.IsWhole ? $"cost {Whole(ship.Cost)} aUEC"
                : ship.Cost == 0 ? "cost not known"
                : $"cost at least {Whole(ship.Cost)} aUEC, a part not known",
        }),
    ];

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
        Table(output, "  ", RunRows(report.Runs, local));
    }

    /// <summary>Each closed run's start, activity, ship, faction, title, hours, profit and rate.</summary>
    internal static List<string[]> RunRows(IEnumerable<RunFigure> runs, TimeZoneInfo local) =>
    [
        .. runs.Select(figure => new[]
        {
            Local(figure.Run.Start, local),
            figure.Run.Activity.Name,
            ConsoleText.Clean(figure.Ship ?? LedgerMeasures.NoShip),
            figure.Run.Activity == RunActivity.Contract ? ConsoleText.Clean(figure.Run.Faction ?? LedgerMeasures.FactionUnknown) : string.Empty,
            ConsoleText.Clean(figure.Run.Title),
            Hours(figure.Hours),
            $"{Signed(figure.Profit)} aUEC",
            figure.RunningCosts > 0 ? $"after {Whole(figure.RunningCosts)} running costs" : string.Empty,
            figure.Rate is { } rate ? $"{Whole(rate)} aUEC/h" : "no rate",
        }),
    ];

    private static void WriteOpenRuns(TextWriter output, MoneyReport report, TimeZoneInfo local, DateTimeOffset now)
    {
        if (report.OpenRuns.Count == 0)
        {
            return;
        }

        output.WriteLine();
        output.WriteLine(OpenRunsTitle);
        Table(output, "  ", OpenRunRows(report, local, now));
    }

    /// <summary>The open runs' table's title.</summary>
    internal const string OpenRunsTitle = "Open runs, with costs and no earning yet, in no figure";

    /// <summary>Each open run's start, activity, title, costs so far and age.</summary>
    internal static List<string[]> OpenRunRows(MoneyReport report, TimeZoneInfo local, DateTimeOffset now) =>
    [
        .. report.OpenRuns.Select(run => new[]
        {
            Local(run.Entries[0].Entry.Time, local),
            run.Activity.Name,
            ConsoleText.Clean(run.Title),
            $"{Whole(run.Costs)} aUEC of costs so far",
            $"{Hours((now - run.Entries[0].Entry.Time).TotalHours)} old",
        }),
    ];

    private static void WriteOutsideRuns(TextWriter output, MoneyReport report)
    {
        if (report.ApartSpent == 0 && report.ApartReceived == 0 && report.RunningCostsOutsideRuns == 0)
        {
            return;
        }

        output.WriteLine();
        foreach (var line in OutsideRuns(report))
        {
            output.WriteLine(line);
        }
    }

    /// <summary>The running costs outside runs and the totals kept apart, each while it is not 0.</summary>
    internal static IEnumerable<string> OutsideRuns(MoneyReport report)
    {
        if (report.RunningCostsOutsideRuns > 0)
        {
            yield return $"Running costs outside runs: {Whole(report.RunningCostsOutsideRuns)} aUEC.";
        }

        if (report.ApartSpent != 0 || report.ApartReceived != 0)
        {
            yield return $"Kept apart from the runs: {Whole(report.ApartSpent)} aUEC spent, {Whole(report.ApartReceived)} aUEC received.";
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

    internal static string Plural(int count, string one, string many) =>
        $"{count.ToString(CultureInfo.InvariantCulture)} {(count == 1 ? one : many)}";

    /// <summary>
    /// Rows of cells in columns, each padded to its widest cell. A column with nothing in it, as the faction of a trade, is
    /// left out, so that it leaves no gap. No rows print nothing. A cell's width is its text elements, so that a
    /// combining character does not count as a column of its own; an East Asian wide character still counts as one
    /// (docs/app-commands.md "The Console Commands").
    /// </summary>
    internal static void Table(TextWriter output, string indent, IReadOnlyList<string[]> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }

        var columns = 0;
        foreach (var row in rows)
        {
            columns = Math.Max(columns, row.Length);
        }

        Span<int> widths = columns <= 64 ? stackalloc int[columns] : new int[columns];
        foreach (var row in rows)
        {
            for (var column = 0; column < row.Length; column++)
            {
                widths[column] = Math.Max(widths[column], Width(row[column]));
            }
        }

        // Each line is put together in one reused buffer, so that the trailing spaces can be cut, and written at once.
        var line = ArrayPool<char>.Shared.Rent(256);
        try
        {
            foreach (var row in rows)
            {
                var length = 0;
                var first = true;
                for (var column = 0; column < row.Length; column++)
                {
                    if (widths[column] == 0)
                    {
                        continue;
                    }

                    var cell = row[column];
                    var padding = widths[column] - Width(cell);
                    var needed = length + (first ? 0 : Gap.Length) + cell.Length + padding;
                    if (needed > line.Length)
                    {
                        var larger = ArrayPool<char>.Shared.Rent(Math.Max(needed, 2 * line.Length));
                        line.AsSpan(0, length).CopyTo(larger);
                        ArrayPool<char>.Shared.Return(line, clearArray: true);
                        line = larger;
                    }

                    if (!first)
                    {
                        Gap.CopyTo(line.AsSpan(length));
                        length += Gap.Length;
                    }

                    cell.CopyTo(line.AsSpan(length));
                    length += cell.Length;
                    line.AsSpan(length, padding).Fill(' ');
                    length += padding;
                    first = false;
                }

                output.Write(indent);
                output.Write(line.AsSpan(0, length).TrimEnd());
                output.WriteLine();
            }
        }
        finally
        {
            // Cleared, since the report's lines are the player's data and the pool's next user is any code.
            ArrayPool<char>.Shared.Return(line, clearArray: true);
        }
    }

    /// <summary>The columns a cell takes: its text elements, counted with no allocation.</summary>
    private static int Width(string cell)
    {
        var count = 0;
        for (var rest = cell.AsSpan(); !rest.IsEmpty; rest = rest[StringInfo.GetNextTextElementLength(rest)..])
        {
            count++;
        }

        return count;
    }
}
