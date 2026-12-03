namespace Quartermaster.Voice.Llm;

/// <summary>What a table's column holds, which decides how a value of it is cleaned or rounded in a query's result (ADR 0027).</summary>
public enum StoreKind
{
    /// <summary>A name from the game, cleaned and cut as a <see cref="GameName"/> is.</summary>
    Name,

    /// <summary>A whole number the store numbers its rows by.</summary>
    Key,

    /// <summary>A fixed word of the app's: an activity, a kind, a grade.</summary>
    Word,

    /// <summary>A local date, <c>YYYY-MM-DD</c>, or a month, <c>YYYY-MM</c>.</summary>
    Date,

    /// <summary>A figure, rounded by its <see cref="StoreUnit"/>.</summary>
    Figure,
}

/// <summary>A figure's unit, which decides how it is rounded and written, as <see cref="Figures"/> writes the fixed tools'.</summary>
public enum StoreUnit
{
    None,

    /// <summary>aUEC, or aUEC per hour, to three significant figures.</summary>
    Aeuc,

    /// <summary>Hours to one decimal place.</summary>
    Hours,

    /// <summary>A share of a tank, given as a fraction, to a whole percent.</summary>
    Share,

    /// <summary>Kilometres to two significant figures.</summary>
    Kilometres,

    /// <summary>A whole count, or SCU.</summary>
    Count,

    /// <summary>Any other stat of the game's, to three significant figures.</summary>
    Number,
}

/// <summary>The kind of a table's column, and a figure's unit.</summary>
public sealed record StoreColumn(StoreKind Kind, StoreUnit Unit = StoreUnit.None);

/// <summary>
/// The store the LLM's <c>query</c> reads, as the spike of #391 builds it (ADR 0025 and ADR 0027, with ADR 0026 proposed): the tables of
/// three schemas, <c>history</c>, <c>universe</c> and <c>has</c>, with the kind of each column, and the views over them,
/// which are the allow-list for queries: a query reads only the views, and a view's columns are the fields the LLM may
/// see (DATA-13). A view works out only figures; every name, word and date is a table's column.
/// </summary>
public static class StoreViews
{
    /// <summary>The schemas, each one database.</summary>
    public static IReadOnlyList<string> Schemas { get; } = ["history", "universe", "has"];

    /// <summary>The tables of each schema, as SQL that creates them in that schema's own database.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Tables { get; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        ["history"] =
        [
            "CREATE TABLE runs (number INTEGER, activity TEXT, ship TEXT, faction TEXT, day TEXT, month TEXT, stop TEXT, body TEXT, profit REAL, hours REAL, run_costs REAL)",
            "CREATE TABLE open_runs (number INTEGER, activity TEXT, ship TEXT, faction TEXT, started TEXT, costs REAL)",
            "CREATE TABLE legs (number INTEGER, ship TEXT, from_stop TEXT, to_stop TEXT, to_body TEXT, day TEXT, month TEXT, hydrogen REAL, quantum REAL, left_out TEXT)",
            "CREATE TABLE payments (number INTEGER, ship TEXT, stop TEXT, body TEXT, kind TEXT, amount REAL, day TEXT, month TEXT, counted TEXT)",
            "CREATE TABLE now_state (place TEXT, body TEXT, system TEXT, ship TEXT, hydrogen REAL, quantum REAL, target TEXT, landed TEXT)",
        ],
        ["universe"] =
        [
            "CREATE TABLE places (name TEXT, kind TEXT, on_place TEXT, body TEXT, system TEXT)",
            "CREATE TABLE place_services (place TEXT, service TEXT)",
            "CREATE TABLE distances (from_place TEXT, to_place TEXT, km REAL)",
            "CREATE TABLE ships (name TEXT, cargo REAL)",
            "CREATE TABLE components (name TEXT, type TEXT, size REAL, grade TEXT, class TEXT, power REAL, shield_hp REAL, shield_regen REAL)",
            "CREATE TABLE loadouts (ship TEXT, component TEXT, count REAL)",
            "CREATE TABLE blueprints (name TEXT, makes TEXT)",
            "CREATE TABLE recipe_parts (blueprint TEXT, material TEXT, quantity REAL)",
            "CREATE TABLE blueprint_sources (blueprint TEXT, faction TEXT, standing TEXT, contract TEXT)",
        ],
        ["has"] =
        [
            "CREATE TABLE held (kind TEXT, name TEXT, quantity REAL, place TEXT, source TEXT, told_on TEXT)",
        ],
    };

    private static readonly StoreColumn Name = new(StoreKind.Name);
    private static readonly StoreColumn Word = new(StoreKind.Word);
    private static readonly StoreColumn Date = new(StoreKind.Date);
    private static readonly StoreColumn Key = new(StoreKind.Key);

    private static StoreColumn Figure(StoreUnit unit) => new(StoreKind.Figure, unit);

    /// <summary>
    /// The kind of every table's column a view reads, by <c>schema.table.column</c>, as SQLite's column metadata names
    /// it; its keys are also the only columns the query's authorizer lets a view read.
    /// </summary>
    public static IReadOnlyDictionary<string, StoreColumn> Kinds { get; } = new Dictionary<string, StoreColumn>(StringComparer.Ordinal)
    {
        ["history.runs.number"] = Key,
        ["history.runs.activity"] = Word,
        ["history.runs.ship"] = Name,
        ["history.runs.faction"] = Name,
        ["history.runs.day"] = Date,
        ["history.runs.month"] = Date,
        ["history.runs.stop"] = Name,
        ["history.runs.body"] = Name,
        ["history.runs.profit"] = Figure(StoreUnit.Aeuc),
        ["history.runs.hours"] = Figure(StoreUnit.Hours),
        ["history.runs.run_costs"] = Figure(StoreUnit.Aeuc),
        ["history.open_runs.number"] = Key,
        ["history.open_runs.activity"] = Word,
        ["history.open_runs.ship"] = Name,
        ["history.open_runs.faction"] = Name,
        ["history.open_runs.started"] = Date,
        ["history.open_runs.costs"] = Figure(StoreUnit.Aeuc),
        ["history.legs.number"] = Key,
        ["history.legs.ship"] = Name,
        ["history.legs.from_stop"] = Name,
        ["history.legs.to_stop"] = Name,
        ["history.legs.to_body"] = Name,
        ["history.legs.day"] = Date,
        ["history.legs.month"] = Date,
        ["history.legs.hydrogen"] = Figure(StoreUnit.Share),
        ["history.legs.quantum"] = Figure(StoreUnit.Share),
        ["history.legs.left_out"] = Word,
        ["history.payments.ship"] = Name,
        ["history.payments.stop"] = Name,
        ["history.payments.body"] = Name,
        ["history.payments.kind"] = Word,
        ["history.payments.amount"] = Figure(StoreUnit.Aeuc),
        ["history.payments.day"] = Date,
        ["history.payments.month"] = Date,
        ["history.payments.counted"] = Word,
        ["history.now_state.place"] = Name,
        ["history.now_state.body"] = Name,
        ["history.now_state.system"] = Name,
        ["history.now_state.ship"] = Name,
        ["history.now_state.hydrogen"] = Figure(StoreUnit.Share),
        ["history.now_state.quantum"] = Figure(StoreUnit.Share),
        ["history.now_state.target"] = Name,
        ["history.now_state.landed"] = Word,
        ["universe.places.name"] = Name,
        ["universe.places.kind"] = Word,
        ["universe.places.on_place"] = Name,
        ["universe.places.body"] = Name,
        ["universe.places.system"] = Name,
        ["universe.place_services.place"] = Name,
        ["universe.place_services.service"] = Word,
        ["universe.distances.from_place"] = Name,
        ["universe.distances.to_place"] = Name,
        ["universe.distances.km"] = Figure(StoreUnit.Kilometres),
        ["universe.ships.name"] = Name,
        ["universe.ships.cargo"] = Figure(StoreUnit.Count),
        ["universe.components.name"] = Name,
        ["universe.components.type"] = Word,
        ["universe.components.size"] = Figure(StoreUnit.Count),
        ["universe.components.grade"] = Word,
        ["universe.components.class"] = Word,
        ["universe.components.power"] = Figure(StoreUnit.Number),
        ["universe.components.shield_hp"] = Figure(StoreUnit.Number),
        ["universe.components.shield_regen"] = Figure(StoreUnit.Number),
        ["universe.loadouts.ship"] = Name,
        ["universe.loadouts.component"] = Name,
        ["universe.loadouts.count"] = Figure(StoreUnit.Count),
        ["universe.blueprints.name"] = Name,
        ["universe.blueprints.makes"] = Name,
        ["universe.recipe_parts.blueprint"] = Name,
        ["universe.recipe_parts.material"] = Name,
        ["universe.recipe_parts.quantity"] = Figure(StoreUnit.Count),
        ["universe.blueprint_sources.blueprint"] = Name,
        ["universe.blueprint_sources.faction"] = Name,
        ["universe.blueprint_sources.standing"] = Name,
        ["universe.blueprint_sources.contract"] = Name,
        ["has.held.kind"] = Word,
        ["has.held.name"] = Name,
        ["has.held.quantity"] = Figure(StoreUnit.Count),
        ["has.held.place"] = Name,
        ["has.held.source"] = Word,
        ["has.held.told_on"] = Date,
    };

    /// <summary>The views the LLM's queries read, created on the query's connection as temporary views over the schemas.</summary>
    public static IReadOnlyList<string> Views { get; } =
    [
        "CREATE TEMP VIEW runs AS SELECT number AS run, activity, ship, faction, day, month, stop, body, profit AS profit_auec, hours, run_costs AS running_costs_auec, profit / hours AS rate_per_hour FROM history.runs",
        "CREATE TEMP VIEW open_runs AS SELECT activity, ship, faction, started, costs AS costs_so_far_auec FROM history.open_runs",
        "CREATE TEMP VIEW legs AS SELECT number AS leg, ship, from_stop, to_stop, to_body, day, month, hydrogen AS hydrogen_share, quantum AS quantum_share, left_out FROM history.legs",
        "CREATE TEMP VIEW stops AS SELECT to_stop AS stop, to_body AS body, day, ship FROM history.legs",
        "CREATE TEMP VIEW running_costs AS SELECT ship, stop, body, kind, amount AS amount_auec, day, month, counted FROM history.payments",
        "CREATE TEMP VIEW now AS SELECT place, body, system, ship, hydrogen AS hydrogen_share, quantum AS quantum_share, target, landed FROM history.now_state",
        "CREATE TEMP VIEW places AS SELECT p.name AS place, p.kind, p.on_place, p.body, p.system, d.km AS km_from_here FROM universe.places p LEFT JOIN (SELECT place FROM history.now_state LIMIT 1) n LEFT JOIN universe.distances d ON d.from_place = n.place AND d.to_place = p.name",
        "CREATE TEMP VIEW place_services AS SELECT place, service FROM universe.place_services",
        "CREATE TEMP VIEW distances AS SELECT from_place, to_place, km AS distance_km FROM universe.distances",
        "CREATE TEMP VIEW ships AS SELECT s.name AS ship, s.cargo AS cargo_scu, sum(c.shield_hp * l.count) AS stock_shield_hp, sum(c.shield_regen * l.count) AS stock_shield_regen_per_second FROM universe.ships s LEFT JOIN universe.loadouts l ON l.ship = s.name LEFT JOIN universe.components c ON c.name = l.component GROUP BY s.name",
        "CREATE TEMP VIEW stock_components AS SELECT l.ship, l.component, c.type, c.size, l.count FROM universe.loadouts l JOIN universe.components c ON c.name = l.component",
        "CREATE TEMP VIEW components AS SELECT name AS component, type, size, grade, class, power AS power_output, shield_hp, shield_regen AS shield_regen_per_second FROM universe.components",
        "CREATE TEMP VIEW blueprints AS SELECT name AS blueprint, makes FROM universe.blueprints",
        "CREATE TEMP VIEW recipe_parts AS SELECT blueprint, material, quantity AS quantity_scu FROM universe.recipe_parts",
        "CREATE TEMP VIEW blueprint_sources AS SELECT blueprint, faction, standing, contract FROM universe.blueprint_sources",
        "CREATE TEMP VIEW held AS SELECT kind, name, quantity, place, source, told_on FROM has.held",
        "CREATE TEMP VIEW still_needed AS SELECT r.blueprint, r.material, r.quantity AS needed_scu, coalesce(sum(h.quantity), 0) AS held_scu, max(r.quantity - coalesce(sum(h.quantity), 0), 0) AS short_scu FROM universe.recipe_parts r LEFT JOIN has.held h ON h.name = r.material AND h.kind = 'material' GROUP BY r.blueprint, r.material",
    ];

    /// <summary>The views' names, the only tables a query may name.</summary>
    public static IReadOnlyList<string> ViewNames { get; } =
        ["runs", "open_runs", "legs", "stops", "running_costs", "now", "places", "place_services", "distances", "ships", "stock_components", "components", "blueprints", "recipe_parts", "blueprint_sources", "held", "still_needed"];


    /// <summary>
    /// The functions a query may call: the aggregates and a few of SQLite's own for filtering, with the median and the
    /// quantiles SQLite's own and <c>pooled_rate</c> the app's (ADR 0025).
    /// </summary>
    public static IReadOnlyList<string> Functions { get; } =
        ["count", "sum", "total", "min", "max", "avg", "median", "percentile_cont", "pooled_rate", "coalesce", "ifnull", "lower", "upper", "like", "abs", "date"];

    /// <summary>
    /// The endings of a computed column's name and the unit each gives, longest first, so that a computed figure is
    /// rounded by its name (ADR 0025); a name that is only the ending, such as <c>count</c>, counts too.
    /// </summary>
    public static IReadOnlyList<(string Ending, StoreUnit Unit)> Endings { get; } =
    [
        ("per_second", StoreUnit.Number),
        ("per_hour", StoreUnit.Aeuc),
        ("auec", StoreUnit.Aeuc),
        ("hours", StoreUnit.Hours),
        ("share", StoreUnit.Share),
        ("count", StoreUnit.Count),
        ("output", StoreUnit.Number),
        ("days", StoreUnit.Count),
        ("scu", StoreUnit.Count),
        ("km", StoreUnit.Kilometres),
        ("hp", StoreUnit.Number),
    ];

    /// <summary>The unit a computed column's name gives by its ending, or null for a name with none of <see cref="Endings"/>.</summary>
    public static StoreUnit? UnitOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (var (ending, unit) in Endings)
        {
            if (name.Equals(ending, StringComparison.OrdinalIgnoreCase) || name.EndsWith("_" + ending, StringComparison.OrdinalIgnoreCase))
            {
                return unit;
            }
        }

        return null;
    }
}
