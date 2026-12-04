using Quartermaster.Calendar;
using Quartermaster.Places;
using Quartermaster.Store.Queries;
using Quartermaster.Store.Sqlite;
using Quartermaster.Voice.Llm;

namespace Quartermaster.ConsoleCommands;

/// <summary>
/// The spike of ADR 0035 (#416), for <c>measure-llm --withhold reads</c>: every measure, match and reading the fixed
/// tools give, as a view or a function over the made-up store, so that <c>query</c> and <c>game_action</c> are the only
/// tools. Nothing of the app's uses it. Its measures are worked out by the code as it writes its own database,
/// <see cref="Schema"/>, from the made-up store's <c>history</c> and <c>now</c>; the readings are
/// <see cref="MadeUpLedger"/>'s invented ones; and the places' functions match a name and measure a distance through
/// the made-up store of places, whose positions no view reads.
/// </summary>
internal static class ReadsSpike
{
    /// <summary>The spike's own database, beside the store's three.</summary>
    public const string Schema = "spike";

    private static readonly StoreColumn Name = new(StoreKind.Name);
    private static readonly StoreColumn Word = new(StoreKind.Word);
    private static readonly StoreColumn Date = new(StoreKind.Date);
    private static readonly StoreColumn Aeuc = new(StoreKind.Figure, StoreUnit.Aeuc);
    private static readonly StoreColumn Hours = new(StoreKind.Figure, StoreUnit.Hours);
    private static readonly StoreColumn Share = new(StoreKind.Figure, StoreUnit.Share);
    private static readonly StoreColumn Count = new(StoreKind.Figure, StoreUnit.Count);

    // A temperature to one decimal place, as Hours rounds, and a heart rate or an outside temperature whole, as Count
    // does: the app would give degrees a unit of their own.
    private static readonly StoreColumn Degrees = Hours;

    private static StoreTable Table(string name, params (string Name, StoreColumn Kind)[] columns) =>
        new(Schema, name, [.. columns.Select(c => new StoreTableColumn(c.Name, c.Kind))]);

    /// <summary>Each ship's month: its runs, their profit, its running costs in all and outside runs, the profit after them, and its hours flown.</summary>
    private static readonly StoreTable ShipMonths = Table("ship_months",
        ("ship", Name), ("month", Date), ("runs", Count), ("profit", Aeuc), ("running_costs", Aeuc), ("outside_runs", Aeuc),
        ("profit_after", Aeuc), ("flown", Hours));

    /// <summary>Each route one way, by ship: its legs not spoiled, those spoiled, and the median and quartiles only over four legs or more.</summary>
    private static readonly StoreTable Routes = Table("routes",
        ("ship", Name), ("from_stop", Name), ("to_stop", Name), ("legs", Count), ("spoiled", Count),
        ("usual", Share), ("low", Share), ("high", Share));

    /// <summary>The trip from where the player is to the quantum target: over three legs or more, the usual and most a leg used, and what would be left.</summary>
    private static readonly StoreTable Trip = Table("trip",
        ("ship", Name), ("from_stop", Name), ("to_stop", Name), ("legs", Count), ("usual", Share), ("most", Share),
        ("in_tank", Share), ("left_usual", Share), ("left_most", Share), ("reason", Word));

    /// <summary>The runs still open, with their costs so far and age in days.</summary>
    private static readonly StoreTable OpenRuns = Table("open_runs",
        ("activity", Word), ("faction", Name), ("started", Date), ("costs", Aeuc), ("age", Count));

    /// <summary>What the figures leave out: the open runs, what is kept apart, and the entries waiting for a label.</summary>
    private static readonly StoreTable Books = Table("books",
        ("open_runs", Count), ("open_costs", Aeuc), ("apart_spent", Aeuc), ("apart_income", Aeuc), ("unlabelled", Count));

    /// <summary>The player's character now, each figure with its band as <c>player_status</c> gives it.</summary>
    private static readonly StoreTable Player = Table("player",
        ("health", Share), ("health_band", Word), ("oxygen", Share), ("oxygen_band", Word), ("food", Share), ("food_band", Word),
        ("drink", Share), ("drink_band", Word), ("body_temperature", Degrees), ("body_temperature_band", Word),
        ("heart_rate", Count), ("heart_rate_band", Word), ("breathable", Word), ("outside_temperature", Count), ("crime_stat", Word));

    /// <summary>The ship the player sits in now, as <c>ship_status</c> gives it, with the hydrogen at this burn.</summary>
    private static readonly StoreTable Ship = Table("ship",
        ("ship", Name), ("power", Word), ("shield_power", Word), ("gear", Word), ("vtol", Word), ("landed", Word),
        ("hydrogen", Share), ("quantum", Share), ("lasts", Word), ("decoys", Count), ("noise", Count),
        ("hull", Share), ("hull_band", Word), ("shields", Share), ("shields_band", Word), ("warnings", Count));

    /// <summary>The warning lights lit, each its system's word and its level.</summary>
    private static readonly StoreTable Warnings = Table("warnings", ("light", Word), ("level", Word));

    private static readonly StoreTable[] Tables = [ShipMonths, Routes, Trip, OpenRuns, Books, Player, Ship, Warnings];

    /// <summary>The spike's views, each over its own table but <c>now</c>'s and <c>history</c>'s six the app has.</summary>
    private static readonly string[] Views =
    [
        "CREATE TEMP VIEW ship_months AS SELECT ship, month, runs AS run_count, profit AS profit_auec, running_costs AS running_costs_auec, " +
        "outside_runs AS running_costs_outside_runs_auec, profit_after AS profit_after_running_costs_auec, flown AS flown_hours FROM spike.ship_months",
        "CREATE TEMP VIEW routes AS SELECT ship, from_stop, to_stop, legs AS leg_count, spoiled AS spoiled_count, usual AS usual_hydrogen_share, " +
        "low AS low_hydrogen_share, high AS high_hydrogen_share FROM spike.routes",
        "CREATE TEMP VIEW trip_fuel AS SELECT ship, from_stop, to_stop, legs AS leg_count, usual AS usual_hydrogen_share, most AS most_hydrogen_share, " +
        "in_tank AS hydrogen_share, left_usual AS left_after_usual_share, left_most AS left_after_most_share, reason FROM spike.trip",
        "CREATE TEMP VIEW open_runs AS SELECT activity, faction, started, costs AS costs_auec, age AS age_days FROM spike.open_runs",
        "CREATE TEMP VIEW books AS SELECT open_runs AS open_run_count, open_costs AS open_costs_auec, apart_spent AS kept_apart_spent_auec, " +
        "apart_income AS kept_apart_income_auec, unlabelled AS unlabelled_count FROM spike.books",
        "CREATE TEMP VIEW player_now AS SELECT health AS health_share, health_band, oxygen AS oxygen_share, oxygen_band, food AS food_share, food_band, " +
        "drink AS drink_share, drink_band, body_temperature, body_temperature_band, heart_rate, heart_rate_band, breathable, outside_temperature, crime_stat FROM spike.player",
        "CREATE TEMP VIEW ship_now AS SELECT ship, power, shield_power, gear, vtol, landed, hydrogen AS hydrogen_share, quantum AS quantum_share, " +
        "lasts AS hydrogen_lasts, decoys, noise, hull AS hull_share, hull_band, shields AS shields_share, shields_band, warnings AS warning_count FROM spike.ship",
        "CREATE TEMP VIEW warnings_now AS SELECT light, level FROM spike.warnings",
    ];

    private static readonly string[] ViewNames = ["ship_months", "routes", "trip_fuel", "open_runs", "books", "player_now", "ship_now", "warnings_now"];

    /// <summary>Every table's column the views read, the app's and the spike's.</summary>
    private static readonly string[] Columns =
        [.. QueryViews.Columns, .. Tables.SelectMany(t => t.Columns.Select(c => $"{Schema}.{t.Name}.{c.Name}"))];

    /// <summary>The kind of every table's column, the app's and the spike's, for <see cref="StoreQueryTool"/>.</summary>
    public static IReadOnlyDictionary<string, StoreColumn> Kinds { get; } = StoreTables.Kinds
        .Concat(Tables.SelectMany(t => t.Columns.Select(c => KeyValuePair.Create($"{Schema}.{t.Name}.{c.Name}", c.Kind))))
        .ToDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The spike's database: a writer's connection holding a <c>memdb</c> database open, with its tables filled from the
    /// made-up store's <paramref name="databases"/> and the made-up readings.
    /// </summary>
    public static (SqliteConnection Writer, string Uri) Write(IReadOnlyList<(string Schema, string Uri)> databases, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(databases);
        var uri = $"file:/{Schema}-{Guid.NewGuid():N}?vfs=memdb";
        var writer = SqliteConnection.Open(uri, SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create | SqliteOpenOptions.Uri);
        try
        {
            writer.Execute("PRAGMA temp_store = MEMORY");
            var read = databases.Where(d => d.Schema is StoreTables.History or StoreTables.Now).ToList();
            foreach (var (schema, attached) in read)
            {
                writer.Execute($"ATTACH '{attached}' AS {schema}");
            }

            foreach (var table in Tables)
            {
                writer.Execute(table.Create);
            }

            FillMeasures(writer, today);
            FillReadings(writer);
            foreach (var (schema, _) in read)
            {
                writer.Execute($"DETACH {schema}");
            }

            return (writer, uri);
        }
        catch
        {
            writer.Dispose();
            throw;
        }
    }

    /// <summary>The measures, worked out from the made-up store's tables as the code would from the ledger's.</summary>
    private static void FillMeasures(SqliteConnection writer, DateOnly today)
    {
        // Hours flown are invented: a fifth more than the runs' hours in each ship's month, for the time flown between runs.
        writer.Execute(
            "INSERT INTO ship_months SELECT k.ship, k.month, " +
            "(SELECT count(*) FROM history.runs r WHERE r.ship = k.ship AND r.month = k.month), " +
            "(SELECT total(profit) FROM history.runs r WHERE r.ship = k.ship AND r.month = k.month), " +
            "(SELECT total(amount) FROM history.running_costs c WHERE c.ship = k.ship AND c.month = k.month), " +
            "(SELECT total(amount) FROM history.running_costs c WHERE c.ship = k.ship AND c.month = k.month AND c.against_run = 'no'), " +
            "(SELECT total(profit) FROM history.runs r WHERE r.ship = k.ship AND r.month = k.month) - " +
            "(SELECT total(amount) FROM history.running_costs c WHERE c.ship = k.ship AND c.month = k.month AND c.against_run = 'no'), " +
            "round((SELECT total(hours) FROM history.runs r WHERE r.ship = k.ship AND r.month = k.month) * 1.2, 1) " +
            "FROM (SELECT ship, month FROM history.runs UNION SELECT ship, month FROM history.running_costs) k");

        // The spread only over four legs or more (docs/ledger.md "Routes"), interpolated as the ledger's quartiles are.
        writer.Execute(
            "INSERT INTO routes SELECT ship, from_stop, to_stop, count(hydrogen) FILTER (WHERE spoiled IS NULL), count(spoiled), " +
            "CASE WHEN count(hydrogen) FILTER (WHERE spoiled IS NULL) >= 4 THEN median(hydrogen) FILTER (WHERE spoiled IS NULL) END, " +
            "CASE WHEN count(hydrogen) FILTER (WHERE spoiled IS NULL) >= 4 THEN percentile_cont(hydrogen, 0.25) FILTER (WHERE spoiled IS NULL) END, " +
            "CASE WHEN count(hydrogen) FILTER (WHERE spoiled IS NULL) >= 4 THEN percentile_cont(hydrogen, 0.75) FILTER (WHERE spoiled IS NULL) END " +
            "FROM history.legs GROUP BY ship, from_stop, to_stop");

        // The usual leg only over three legs or more (docs/ledger.md "The Fuel a Leg Usually Takes").
        writer.Execute(
            "INSERT INTO trip SELECT n.ship, n.place, n.target, count(l.hydrogen), " +
            "CASE WHEN count(l.hydrogen) >= 3 THEN median(l.hydrogen) END, CASE WHEN count(l.hydrogen) >= 3 THEN max(l.hydrogen) END, " +
            "n.hydrogen, CASE WHEN count(l.hydrogen) >= 3 THEN n.hydrogen - median(l.hydrogen) END, " +
            "CASE WHEN count(l.hydrogen) >= 3 THEN n.hydrogen - max(l.hydrogen) END, " +
            "CASE WHEN n.ship IS NULL THEN 'no ship seated' WHEN n.target IS NULL THEN 'no target' WHEN count(l.hydrogen) < 3 THEN 'fewer than three legs' END " +
            "FROM now.state n LEFT JOIN history.legs l ON l.ship = n.ship AND l.from_stop = n.place AND l.to_stop = n.target AND l.spoiled IS NULL " +
            "GROUP BY n.ship, n.place, n.target, n.hydrogen");

        using (var open = writer.Prepare("INSERT INTO open_runs SELECT activity, faction, started, costs, CAST(julianday(?) - julianday(started) AS INTEGER) FROM history.open_runs"))
        {
            open.Bind(1, LocalCalendar.DayOf(today));
            while (open.Step())
            {
            }
        }

        // What is kept apart and what waits for a label are invented, as the made-up ledger's ledger_status has them.
        writer.Execute("INSERT INTO books SELECT count(*), total(costs), 45000, 0, 3 FROM history.open_runs");
    }

    /// <summary>The made-up ledger's invented readings, with the bands its status tools give.</summary>
    private static void FillReadings(SqliteConnection writer)
    {
        var ledger = new MadeUpLedger();
        var player = ledger.PlayerStatusAsync(CancellationToken.None).GetAwaiter().GetResult();
        var ship = ledger.ShipStatusAsync(CancellationToken.None).GetAwaiter().GetResult();
        var hydrogen = ledger.HydrogenAsync(CancellationToken.None).GetAwaiter().GetResult();

        // The figures are MadeUpLedger's own, unrounded; each band is the one its tool gives.
        var (raw, rawShip) = (MadeUpLedger.Player, MadeUpLedger.Ship);
        Insert(writer, Player,
            raw.Health, player.Health?.Band, raw.Oxygen, player.Oxygen?.Band, raw.Hunger, player.Food?.Band, raw.Thirst, player.Drink?.Band,
            raw.BodyTemperature, player.BodyTemperature?.Band, raw.HeartRate, player.HeartRate?.Band, player.Breathable?.Band,
            raw.OutsideTemperature, player.CrimeStat?.Band);
        Insert(writer, Ship,
            ship.Ship?.Text, ship.Power?.Band, ship.ShieldPower?.Band, ship.Gear?.Band, ship.Vtol?.Band, ship.Landed?.Band,
            rawShip.Hydrogen, rawShip.Quantum, hydrogen.Lasts, rawShip.Decoys, rawShip.Noise, rawShip.Hull, ship.Hull?.Band,
            rawShip.Shields, ship.Shields?.Band, (long)(ship.Warnings?.Count ?? 0));
        foreach (var warning in ship.Warnings ?? [])
        {
            Insert(writer, Warnings, warning.Light, warning.Level);
        }
    }

    private static void Insert(SqliteConnection writer, StoreTable table, params object?[] row)
    {
        using var insert = writer.Prepare(table.Insert);
        for (var i = 0; i < row.Length; i++)
        {
            insert.Bind(i + 1, row[i]);
        }

        while (insert.Step())
        {
        }
    }

    /// <summary>
    /// Opens the guarded connection on the store's databases and the spike's, with the app's views and the spike's,
    /// and the places' functions over <paramref name="places"/>.
    /// </summary>
    public static QueryConnection Open(IReadOnlyList<(string Schema, string Uri)> databases, PlaceIndex places) =>
        QueryConnection.Open(":memory:", databases, [.. QueryViews.All, .. Views], [.. QueryViews.Names, .. ViewNames], Columns, QueryViews.Functions, Functions(places));

    /// <summary>The function that matches a place's name as the place tools match it.</summary>
    public const string PlaceNamed = "place_named";

    /// <summary>The function that gives the straight-line distance between two places in one system.</summary>
    public const string DistanceKm = "distance_km";

    /// <summary>
    /// <see cref="PlaceNamed"/>: the charts' name of the place that best matches what was said, as <c>where_is</c>
    /// finds it, or null; and <see cref="DistanceKm"/>: the kilometres between two places, each matched the same way,
    /// or null when either has no position or they are in different systems.
    /// </summary>
    public static IReadOnlyList<QueryFunction> Functions(PlaceIndex places)
    {
        ArgumentNullException.ThrowIfNull(places);
        Place? Found(object? said) => said is string { Length: > 0 } text && places.Find(text) is [var best, ..] ? best : null;
        return
        [
            new(PlaceNamed, 1, arguments => Found(arguments[0])?.Name),
            new(DistanceKm, 2, arguments =>
                Found(arguments[0]) is { Position: { } from } first && Found(arguments[1]) is { Position: { } to } second
                && places.SystemOf(first) is { } system && places.SystemOf(second) == system
                    ? from.DistanceTo(to) / 1000
                    : null),
        ];
    }

    /// <summary>
    /// <c>query</c> as the spike offers it, the only tool that reads: every view the app has and the spike's, and the
    /// places' functions, in a description kept as short as it can be.
    /// </summary>
    public static ToolDefinition QueryTool { get; } = new(
        LlmTools.Query,
        "Call for anything about the player's books, legs, ship, character or the charts. Write one SQLite SELECT over these views; several queries may go in one response. " +
        "runs(run, activity, ship, faction, day, month, stop, body, profit_auec, hours, running_costs_auec, rate_per_hour): each closed run; activity is " + string.Join(", ", LlmTools.Activities) + "; profit is already net of the running costs counted against it; stop and body are where its work ended; the highest run is the latest. " +
        "legs(leg, ship, from_stop, from_body, to_stop, to_body, day, month, hydrogen_share, quantum_share, spoiled, version): the fuel each leg used; spoiled is the reason a leg is left out of the fuel figures, so keep the others with spoiled IS NULL; the highest leg is the latest. " +
        "stops(leg, stop, body, ship, day, month): each arrival, a visit. " +
        "running_costs(ship, stop, body, kind, amount_auec, day, month, against_run): each payment, kind fuel, repair, ammunition or unknown, against_run yes or no; the player's own past payments, never today's prices; an unknown kind may leave a kind's figure short. " +
        "ship_months(ship, month, run_count, profit_auec, running_costs_auec, running_costs_outside_runs_auec, profit_after_running_costs_auec, flown_hours): each ship's month; profit_after_running_costs_auec takes off the costs outside runs too. " +
        "routes(ship, from_stop, to_stop, leg_count, spoiled_count, usual_hydrogen_share, low_hydrogen_share, high_hydrogen_share): each route one way; usual is the median, low to high the middle half of the legs, given only over four legs or more: with fewer, give each leg from legs. " +
        "trip_fuel(ship, from_stop, to_stop, leg_count, usual_hydrogen_share, most_hydrogen_share, hydrogen_share, left_after_usual_share, left_after_most_share, reason): whether the fuel lasts from where the player is to the quantum target, from three legs or more, else reason says why; left below 0% means the tank runs dry. " +
        "open_runs(activity, faction, started, costs_auec, age_days): the runs still open. books(open_run_count, open_costs_auec, kept_apart_spent_auec, kept_apart_income_auec, unlabelled_count): what the figures leave out. " +
        "places(place, kind, on_place, body, system, service): the charts, one row for each service, so count DISTINCT place; kind is " + string.Join(", ", LlmTools.Kinds) + "; service is " + string.Join(", ", LlmTools.Services) + "; repair, refuel and rearm are vehicle_services. " +
        "now(place, body, system, ship, hydrogen_share, quantum_share, target, landed): where the player is. " +
        "player_now(health_share, health_band, oxygen_share, oxygen_band, food_share, food_band, drink_share, drink_band, body_temperature, body_temperature_band, heart_rate, heart_rate_band, breathable, outside_temperature, crime_stat): the character, food and drink being how fed and watered. " +
        "ship_now(ship, power, shield_power, gear, vtol, landed, hydrogen_share, quantum_share, hydrogen_lasts, decoys, noise, hull_share, hull_band, shields_share, shields_band, warning_count) and warnings_now(light, level): the ship the player sits in; hydrogen_lasts is how long it lasts at this burn. " +
        "A band unknown is not known, never fine; a figure with no band is said as itself. No row: nothing can be read now. " +
        "place_named('Miler''s Rest') gives the charts' name of the place said; distance_km(a, b) the straight-line km between two places, so say about; the nearest is ORDER BY distance_km(place, (SELECT place FROM now)); two places on one body are both there, with no distance. " +
        "day is YYYY-MM-DD and month YYYY-MM, local; today is in the first message. Match a name with LIKE and %. For the latest row, ORDER BY DESC LIMIT 1: a computed column holds only a figure. " +
        "Name each computed column with its unit's ending: _auec, _per_hour, _hours, _share, _count, _days or _km. A rate over several runs is pooled_rate(profit_auec, hours), never avg(rate_per_hour); a usual figure is median(x). " +
        "At most 20 rows come back, with count. " +
        "Example: SELECT faction, pooled_rate(profit_auec, hours) AS rate_per_hour FROM runs WHERE ship LIKE '%Cutlass%' GROUP BY faction ORDER BY rate_per_hour DESC.",
        """{"type": "object", "properties": {"sql": {"type": "string", "minLength": 1, "maxLength": 2048, "description": "one SQLite SELECT over the views"}}, "required": ["sql"], "additionalProperties": false}""");
}
