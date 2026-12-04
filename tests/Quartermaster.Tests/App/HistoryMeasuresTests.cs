using Quartermaster.App;
using Quartermaster.Ledger;
using Quartermaster.Places;
using Quartermaster.Store.Sqlite;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.App;

/// <summary>
/// The ledger's measures as the store's tables and views (ADR 0035, docs/crew-member.md "The Tables"): <c>history</c> is
/// built from one made-up ledger, and each view's figures are checked against the answer the fixed tool gives over the
/// same ledger, so that a query and the tool agree.
/// </summary>
public sealed class HistoryMeasuresTests : IDisposable
{
    private const string Cutlass = "DRAK_Cutlass_Black";
    private const string Prospector = "MISC_Prospector";
    private const string Port = "OOC_Port_A";
    private const string Beacon = "beacon_42";

    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = T0.AddDays(3);

    private static readonly PlaceIndex Places = new(new PlaceStore(PlaceStore.CurrentFormat, "LIVE", "made-up", "0.0", "0", T0,
    [
        new("Sys", "Made-Up System", PlaceKind.System, null, true, null, [], []),
        new("Port", "Made-Up Port", PlaceKind.Station, "Sys", true, null, [], [Port, "OOC_Port_B"]),
    ]));

    private readonly CrewStore _store = CrewStore.Open();
    private readonly List<LedgerRecord> _records = Ledger();
    private readonly LedgerQueries _queries;

    public HistoryMeasuresTests()
    {
        _queries = new LedgerQueries(
            _ => Task.FromResult<IReadOnlyList<LedgerRecord>>(_records),
            TimeZoneInfo.Utc,
            new FixedTime(Now),
            () => new TripNow(null, false, null, null, null, null),
            StopNames.Through(() => Places),
            () => Places);
        _store.Write(HistoryAdapter.Rows(_records, TimeZoneInfo.Utc, Places, new FixedTime(Now)));
    }

    public void Dispose() => _store.Dispose();

    [Fact]
    public async Task ShipMonths_EachShipAndMonth_AgreesWithEarningsByShipAndWithRunningCosts()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var months = new[] { "2026-11", "2026-12" };
        var expected = new List<List<object?>>();
        foreach (var month in months)
        {
            var earned = (await _queries.EarningsAsync(new LedgerPeriod(month), EarningsBy.Ship, cancellation)).Groups;
            var paid = (await _queries.RunningCostsAsync(new LedgerPeriod(month), cancellation)).Ships;
            foreach (var ship in earned.Select(g => g.Ship!.Text).Union(paid.Select(s => s.Ship.Text)).Order(StringComparer.Ordinal))
            {
                var group = earned.SingleOrDefault(g => g.Ship!.Text == ship);
                var cost = paid.SingleOrDefault(s => s.Ship.Text == ship);
                expected.Add([ship, month, group?.Runs ?? "0", group?.Profit ?? "0", cost?.Total ?? "0", cost?.OutsideRuns ?? "0", group?.ProfitAfterRunningCosts ?? "0", cost?.HoursFlown ?? "0.0"]);
            }
        }

        var rows = Read(
            "SELECT ship, month, run_count, profit_auec, running_costs_auec, running_costs_outside_runs_auec, profit_after_running_costs_auec, flown_hours " +
            "FROM ship_months ORDER BY month, ship", QueryViews.ShipMonths);

        Assert.Equal(expected.Count, rows.Count);
        Assert.Contains(expected, e => (string)e[0]! == "Prospector");
        Assert.Contains(expected, e => (string)e[1]! == "2026-12");
        Assert.Contains(expected, e => (string)e[5]! != "0");
        Assert.Equal(expected.Select(e => string.Join('|', e)), rows.Select(r => string.Join('|', (string)r[0]!, (string)r[1]!, Figures.Count((long)r[2]!), Figures.Aeuc((long)r[3]!), Figures.Aeuc((long)r[4]!), Figures.Aeuc((long)r[5]!), Figures.Aeuc((long)r[6]!), Figures.Hours((double)r[7]!))));
    }

    [Fact]
    public async Task Routes_EachRouteOneWay_AgreesWithFuelRoutes_AndGivesTheSpreadOnlyFromFourLegs()
    {
        var result = await _queries.FuelRoutesAsync(currentShip: false, null, null, TestContext.Current.CancellationToken);
        var expected = result.Routes
            .Select(r =>
            {
                var hydrogen = r.Kinds.Single(k => k.Kind == "hydrogen");
                return string.Join('|', r.Ship.Text, r.From.Text, r.To.Text, hydrogen.Legs, hydrogen.Spread?.Median, hydrogen.Spread?.LowerQuartile, hydrogen.Spread?.UpperQuartile);
            })
            .Order(StringComparer.Ordinal)
            .ToList();

        var rows = Read(
            "SELECT ship, from_stop, to_stop, leg_count, spoiled_count, usual_hydrogen_share, low_hydrogen_share, high_hydrogen_share FROM routes",
            QueryViews.Routes);
        var said = rows
            .Select(r => string.Join('|', (string)r[0]!, (string)r[1]!, (string)r[2]!, Figures.Count((long)r[3]!), r[5] is double m ? Figures.Share(m) : null, r[6] is double l ? Figures.Share(l) : null, r[7] is double h ? Figures.Share(h) : null))
            .Order(StringComparer.Ordinal)
            .ToList();

        // Only routes with a leg that counts are in the tool's answer; the view adds those with only spoiled legs, last.
        Assert.Equal(expected, said.Where(s => !s.Contains("|0|", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.NotEmpty(result.Spoiled);
        Assert.Contains(rows, r => r[5] is double && (long)r[3]! >= 4);
        Assert.Contains(rows, r => r[5] is null && (long)r[3]! is > 0 and < 4);
        Assert.Equal(result.Spoiled.Sum(s => int.Parse(s.Legs, System.Globalization.CultureInfo.InvariantCulture)), rows.Sum(r => (long)r[4]!));
    }

    [Fact]
    public async Task OpenRunsAndBooks_AgreeWithLedgerStatus()
    {
        var status = await _queries.StatusAsync(TestContext.Current.CancellationToken);

        var open = Read("SELECT activity, costs_auec, age_days FROM open_runs ORDER BY costs_auec DESC", QueryViews.OpenRuns);
        var books = Assert.Single(Read(
            "SELECT open_run_count, open_costs_auec, kept_apart_spent_auec, kept_apart_income_auec, unlabelled_count FROM books", QueryViews.Books));

        Assert.NotEmpty(status.OpenRuns);
        Assert.NotEqual("0", status.IncomeApart);
        Assert.Equal(
            status.OpenRuns.Select(r => $"{r.Activity}|{r.CostsSoFar}|{r.AgeDays}"),
            open.Select(r => $"{r[0]}|{Figures.Aeuc((long)r[1]!)}|{Figures.Count((long)r[2]!)}"));
        Assert.Equal(
            (status.OpenRunsCount, status.SpendingApart, status.IncomeApart, status.WaitingForLabel),
            (Figures.Count((long)books[0]!), Figures.Aeuc((long)books[2]!), Figures.Aeuc((long)books[3]!), Figures.Count((long)books[4]!)));
        Assert.Equal(Figures.Aeuc(status.OpenRuns.Sum(r => long.Parse(r.CostsSoFar.Replace(",", "", StringComparison.Ordinal), System.Globalization.CultureInfo.InvariantCulture))), Figures.Aeuc((long)books[1]!));
    }

    [Fact]
    public void TheNewColumns_EachHasItsKind_AndTheViewsReadOnlyColumnsTheAllowListNames()
    {
        foreach (var table in new[] { StoreTables.ShipMonths, StoreTables.Routes, StoreTables.Books, StoreTables.OpenRuns })
        {
            foreach (var column in table.Columns)
            {
                Assert.True(StoreTables.Kinds.ContainsKey($"{table.Schema}.{table.Name}.{column.Name}"));
            }
        }

        foreach (var view in new[] { "ship_months", "routes", "open_runs", "books" })
        {
            Assert.Contains(view, QueryViews.Names);
        }

        Assert.All(StoreTables.ShipMonths.Columns.Concat(StoreTables.Routes.Columns).Concat(StoreTables.Books.Columns),
            c => Assert.Contains(QueryViews.Columns, n => n.EndsWith("." + c.Name, StringComparison.Ordinal)));
    }

    /// <summary>
    /// Two ships over two months, the closed runs of three contracts and a mining run, a repair outside the runs, an open
    /// contract with a cost, income kept apart, a credit no rule places, and legs between two ports, five on one route and one spoiled.
    /// </summary>
    private static List<LedgerRecord> Ledger()
    {
        var flying = Context(Cutlass, landed: false);
        var landed = Context(Cutlass, landed: true) with { Armistice = "inside" };
        LedgerRecord Contract(double minutes, string id, string state) =>
            Record(LedgerKinds.Contract, minutes, null) with { State = state, Title = "Made-Up Job", Issuer = "Crusader Security", Contract = id };
        LedgerRecord Balance(double minutes, long value, LedgerContext at) => Record(LedgerKinds.Balance, minutes, at) with { Value = value };
        LedgerRecord Arrived(double minutes, string to, string ship = Cutlass) => Record(LedgerKinds.Quantum, minutes, Context(ship, landed: false) with { Destination = to }, QuantumStates.Arrived);

        List<LedgerRecord> records =
        [
            Record(LedgerKinds.SessionStart, 0, null),
            Record(LedgerKinds.SessionInGame, 0, null),
            Contract(0, "1", ContractStates.Tracked),
            Balance(0, 1_000, flying),
            Arrived(5, Port),
            Balance(36, 13_437, flying),
            Contract(36, "1", "completed"),
            Contract(40, "2", ContractStates.Tracked),
            Arrived(50, "OOC_Port_B"),
            Balance(70, 20_000, flying),
            Contract(70, "2", "completed"),

            // A repair outside the runs, in the same month.
            Balance(80, 19_200, landed),
            Record(LedgerKinds.Label, 81, null) with { For = "entry", Entry = T0.AddMinutes(80), Amount = -800, Place = "running", Cost = RunningCosts.Repair },


            // A credit nothing places, which waits for a label.
            Balance(100, 18_900, landed),
        ];

        // Five legs of one route, hydrogen used 10% to 40%, and one back; one leg refilled on the way.
        double[] used = [0.10, 0.30, 0.20, 0.40, 0.25];
        for (var i = 0; i < used.Length; i++)
        {
            records.AddRange(Leg(200 + (i * 60), used[i]));
        }

        records.AddRange(Leg(600, 0.15, from: "OOC_Port_B", to: Beacon));
        records.AddRange(Leg(700, -0.3));

        // A later month, from another ship: a mining run.
        var later = 60 * 24 * 35;
        var mining = Context(Prospector, landed: false);
        var onFoot = new LedgerContext { Seat = "ON_FOOT" };
        records.AddRange(
        [
            Contract(later, "4", ContractStates.Tracked),
            Arrived(later + 5, Port, Prospector),
            Balance(later + 10, 40_000, mining),
            Balance(later + 40, 52_000, mining),
            Contract(later + 40, "4", "completed"),
            Balance(later + 50, 51_500, Context(Prospector, landed: true) with { Armistice = "inside" }),
            // On foot, a cost the player labels as a contract's, which opens a run with no earning, and income kept apart.
            Balance(later + 60, 50_700, onFoot),
            Balance(later + 61, 51_000, onFoot),
            Record(LedgerKinds.Label, later + 100, null) with { For = LabelFor.Kind, Match = new LedgerMatch { Credit = false, Seat = "ON_FOOT" }, Place = LabelPlaces.Run, Activity = Activities.Contract, Part = RunParts.Cost },
            Record(LedgerKinds.Label, later + 100, null) with { For = LabelFor.Kind, Match = new LedgerMatch { Credit = true, Seat = "ON_FOOT" }, Place = LabelPlaces.Apart },
        ]);
        return records;
    }

    /// <summary>A leg from <paramref name="from"/> to the port, with hydrogen <paramref name="used"/> less at its end; a negative figure is a refill.</summary>
    private static List<LedgerRecord> Leg(double start, double used, string from = Port, string to = "OOC_Port_B") =>
    [
        Record(LedgerKinds.Quantum, start, Context(Cutlass, landed: false) with { Destination = from }, QuantumStates.Arrived),
        Record(LedgerKinds.Landing, start + 1, Context(Cutlass, landed: true) with { Hydrogen = 0.5 }),
        Record(LedgerKinds.Landing, start + 10, Context(Cutlass, landed: false) with { Hydrogen = 0.5 }),
        Record(LedgerKinds.Quantum, start + 11, Context(Cutlass, landed: false) with { Destination = to }, QuantumStates.Targeted),
        Record(LedgerKinds.Quantum, start + 12, Context(Cutlass, landed: false) with { Destination = to }, QuantumStates.Arrived),
        Record(LedgerKinds.Landing, start + 15, Context(Cutlass, landed: true) with { Hydrogen = 0.5 - used }),
    ];

    private static LedgerContext Context(string ship, bool landed) =>
        new() { Seat = Seats.Seated, Role = CrewRoles.Pilot, Ship = ship, Landed = landed, Power = true };

    private static LedgerRecord Record(string kind, double minutes, LedgerContext? at, string? state = null) =>
        new() { Kind = kind, Time = T0.AddMinutes(minutes), Game = "LIVE 4.10.0.1", Session = T0, At = at, State = state };

    private List<object?[]> Read(string sql, string view)
    {
        using var reader = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Uri);
        foreach (var (schema, uri) in _store.Databases)
        {
            reader.Execute($"ATTACH '{uri}' AS {schema}");
        }

        reader.Execute(view);
        using var statement = reader.Prepare(sql);
        var rows = new List<object?[]>();
        while (statement.Step())
        {
            var row = new object?[statement.ColumnCount];
            for (var i = 0; i < row.Length; i++)
            {
                row[i] = statement.Kind(i) switch
                {
                    SqliteValueKind.WholeNumber => statement.GetInt64(i),
                    SqliteValueKind.Real => statement.GetDouble(i),
                    SqliteValueKind.Null => null,
                    _ => statement.GetText(i),
                };
            }

            rows.Add(row);
        }

        return rows;
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
