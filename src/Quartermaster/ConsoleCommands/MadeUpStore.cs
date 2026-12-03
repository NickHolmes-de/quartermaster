using System.Globalization;
using System.Text;
using Quartermaster.Calendar;
using Quartermaster.Store.Queries;
using Quartermaster.Store.Sqlite;
using Quartermaster.Voice.Llm;

namespace Quartermaster.ConsoleCommands;

/// <summary>
/// A made-up store for the spike of #391, in SQLite <c>memdb</c> databases, one for each of
/// <see cref="StoreViews.Schemas"/>, with invented runs, legs, payments and places in the spirit of
/// <see cref="MadeUpLedger"/>, and a few made-up rows of the universe (ships with their shields, components, a
/// blueprint's recipe and who gives it) and of <c>has</c>, so that no player's data reaches the API while
/// <c>query</c> is measured. Its dates are set from the clock: this month's work on its first day and today, last
/// month's on its 15th. It holds the writer's connections open, since a <c>memdb</c> database lives only while one is.
/// </summary>
internal sealed class MadeUpStore : IDisposable
{
    private readonly List<SqliteConnection> _writers = [];

    public MadeUpStore(TimeProvider? time = null, Action<StoreQueryRun>? ran = null)
    {
        var clock = time ?? TimeProvider.System;
        var today = LocalCalendar.LocalDate(clock.GetUtcNow(), clock.LocalTimeZone);
        var id = Guid.NewGuid().ToString("N");
        var uris = StoreViews.Schemas.ToDictionary(s => s, s => $"file:/madeup-{s}-{id}?vfs=memdb", StringComparer.Ordinal);
        try
        {
            foreach (var schema in StoreViews.Schemas)
            {
                var writer = SqliteConnection.Open(uris[schema], SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create | SqliteOpenOptions.Uri);
                _writers.Add(writer);
                foreach (var table in StoreViews.Tables[schema])
                {
                    writer.Execute(table);
                }

                foreach (var insert in Rows(schema, today))
                {
                    writer.Execute(insert);
                }
            }

            Connection = QueryConnection.Open(
                ":memory:",
                [.. StoreViews.Schemas.Select(s => (s, uris[s]))],
                StoreViews.Views,
                StoreViews.ViewNames,
                [.. StoreViews.Kinds.Keys],
                StoreViews.Functions);
        }
        catch
        {
            Dispose();
            throw;
        }

        Tool = new StoreQueryTool(Connection, ran);
    }

    /// <summary>The guarded connection the queries run on.</summary>
    public QueryConnection Connection { get; } = null!;

    /// <summary>The <c>query</c> tool over it.</summary>
    public StoreQueryTool Tool { get; }

    public void Dispose()
    {
        Connection?.Dispose();
        foreach (var writer in _writers)
        {
            writer.Dispose();
        }
    }

    private const string Cutlass = "Cutlass Black";
    private const string Prospector = "Prospector";
    private const string Security = "Crusader Security";
    private const string Covalex = "Covalex Shipping";
    private const string Everus = "Everus Harbor";
    private const string Lorville = "Lorville";
    private const string Millers = "Miller's Rest";
    private const string Against = "against a run";
    private const string Outside = "outside runs";

    /// <summary>The made-up places, with invented positions in metres.</summary>
    internal static IReadOnlyList<(string Name, string Kind, string? On, string? Body, double X, double Y, double Z, string[] Services)> Places { get; } =
    [
        ("Hurston", "planet", "Stanton", "Hurston", 1.2e10, 0, 0, []),
        (Lorville, "city", "Hurston", "Hurston", 1.2e10, 1e6, 0, ["vehicle_services", "medical", "armour", "weapons", "food", "hangar"]),
        (Everus, "station", "Hurston", "Hurston", 1.2e10, 0, 1.4e6, ["docking", "refinery", "food"]),
        ("Baker's Reach", "station", "Hurston", "Hurston", 1.2e10, 0, -5e7, ["docking"]),
        ("Arial", "moon", "Hurston", "Arial", 1.2e10 + 4e8, 0, 0, []),
        (Millers, "outpost", "Arial", "Arial", 1.2e10 + 4e8, 3e5, 0, ["landing_pad", "vehicle_services"]),
        ("Kerrow Post", "outpost", "Arial", "Arial", 1.2e10 + 4e8, -3e5, 0, ["landing_pad"]),
        ("Green Glade Station", "station", "Stanton", null, 1.1e10, 0, 0, ["vehicle_services", "medical", "armour", "refinery"]),
        ("Crusader", "planet", "Stanton", "Crusader", -2e10, 0, 0, []),
        ("Orison", "city", "Crusader", "Crusader", -2e10, 1e6, 0, ["vehicle_services", "medical", "clothing"]),
        ("Seraphim Station", "station", "Crusader", "Crusader", -2e10, 0, 2e6, ["docking", "vehicle_services"]),
    ];

    /// <summary>The body a place is on or around, for a stop's row.</summary>
    private static string? BodyOf(string place) => Places.First(p => p.Name == place).Body;

    private static IEnumerable<string> Rows(string schema, DateOnly today)
    {
        var day = LocalCalendar.DayOf(today);
        var first = LocalCalendar.DayOf(new DateOnly(today.Year, today.Month, 1));
        var lastMonth = today.AddMonths(-1);
        var fifteenth = LocalCalendar.DayOf(new DateOnly(lastMonth.Year, lastMonth.Month, 15));
        static string Month(string date) => date[..7];
        return schema switch
        {
            "history" =>
            [
                Insert("runs",
                    [1, "contract", Cutlass, Security, fifteenth, Month(fifteenth), Lorville, "Hurston", 22_000, 1.0, 1_500],
                    [2, "trade", Cutlass, null, fifteenth, Month(fifteenth), "Orison", "Crusader", 8_450, 0.8, 700],
                    [3, "mining", Prospector, null, fifteenth, Month(fifteenth), Everus, "Hurston", 14_000, 1.0, 0],
                    [4, "contract", Cutlass, Security, first, Month(first), Lorville, "Hurston", 30_000, 1.2, 1_200],
                    [5, "contract", Cutlass, Security, first, Month(first), Lorville, "Hurston", 26_000, 1.0, 0],
                    [6, "contract", Cutlass, Covalex, first, Month(first), Millers, "Arial", 18_000, 1.0, 950],
                    [7, "mining", Prospector, null, first, Month(first), Everus, "Hurston", 16_000, 1.0, 0],
                    [8, "mining", Prospector, null, day, Month(day), Everus, "Hurston", 25_000, 1.5, 800],
                    [9, "contract", Cutlass, Security, day, Month(day), Lorville, "Hurston", 12_400, 0.6, 2_000]),
                Insert("open_runs", [[10, "contract", Cutlass, Security, day, 2_300]]),
                Insert("legs", [.. Legs(fifteenth, first, day).Select((leg, i) => new object?[] { i + 1, Cutlass, leg.From, leg.To, BodyOf(leg.To), leg.Day, Month(leg.Day), leg.Hydrogen, null, leg.Hydrogen is null ? "refilled on the way" : null })]),
                Insert("payments",
                    [1, Cutlass, Lorville, "Hurston", "fuel", 1_200, first, Month(first), Against],
                    [2, Cutlass, Lorville, "Hurston", "repair", 4_200, first, Month(first), Outside],
                    [3, Prospector, Everus, "Hurston", "fuel", 800, day, Month(day), Against],
                    [4, Cutlass, Lorville, "Hurston", "repair", 2_000, day, Month(day), Against],
                    [5, Cutlass, Millers, "Arial", "ammunition", 950, first, Month(first), Against],
                    [6, Cutlass, Everus, "Hurston", "fuel", 600, day, Month(day), Outside],
                    [7, Cutlass, Lorville, "Hurston", "ammunition", 1_500, fifteenth, Month(fifteenth), Against],
                    [8, Cutlass, Everus, "Hurston", "repair", 3_050, fifteenth, Month(fifteenth), Outside],
                    [9, Cutlass, "Orison", "Crusader", "fuel", 700, fifteenth, Month(fifteenth), Against]),
                Insert("now_state", [[Everus, "Hurston", "Stanton", Cutlass, 0.40, null, Lorville, "no"]]),
            ],
            "universe" =>
            [
                Insert("places", [.. Places.Select(p => new object?[] { p.Name, p.Kind, p.On, p.Body, "Stanton" })]),
                Insert("place_services", [.. Places.SelectMany(p => p.Services.Select(s => new object?[] { p.Name, s }))]),
                Insert("distances", [.. Places.SelectMany(a => Places.Select(b => new object?[] { a.Name, b.Name, Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2)) / 1000 }))]),
                Insert("ships", [Cutlass, 46], ["Asgard", 180], [Prospector, 32]),
                Insert("components",
                    ["Bulwark", "shield_generator", 1, "C", "civilian", null, 4_800, 320],
                    ["Rampart", "shield_generator", 2, "B", "industrial", null, 9_600, 540],
                    ["Ardent", "power_plant", 2, "A", "military", 9_000, null, null],
                    ["Hearth", "power_plant", 2, "C", "civilian", 7_500, null, null]),
                Insert("loadouts", [Cutlass, "Bulwark", 2], [Cutlass, "Hearth", 1], ["Asgard", "Rampart", 2], ["Asgard", "Hearth", 1], [Prospector, "Bulwark", 1]),
                Insert("blueprints", [["Ardent", "Ardent"]]),
                Insert("recipe_parts", ["Ardent", "Agricium", 12], ["Ardent", "Laranite", 8], ["Ardent", "Taranite", 4]),
                Insert("blueprint_sources", [["Ardent", Covalex, "Senior Contractor", "Priority Hauling"]]),
            ],
            _ =>
            [
                Insert("held",
                    ["material", "Agricium", 5, Everus, "told", first],
                    ["material", "Laranite", 8, Everus, "seen", first],
                    ["component", "Rampart", 1, Everus, "told", first]),
            ],
        };
    }

    /// <summary>The Cutlass's legs in the order flown: last month's on its 15th, this month's on its first day, and today's.</summary>
    private static IEnumerable<(string From, string To, string Day, double? Hydrogen)> Legs(string fifteenth, string first, string today) =>
    [
        (Everus, Lorville, fifteenth, 0.10),
        (Lorville, Everus, fifteenth, 0.09),
        (Everus, Lorville, fifteenth, 0.14),
        (Lorville, Everus, fifteenth, 0.13),
        (Everus, "Green Glade Station", fifteenth, 0.05),
        ("Green Glade Station", Everus, fifteenth, 0.05),
        (Everus, Lorville, first, 0.12),
        (Lorville, Everus, first, 0.11),
        (Everus, Lorville, first, 0.11),
        (Lorville, Millers, first, 0.04),
        (Millers, Everus, first, 0.06),
        (Everus, Lorville, today, 0.12),
        (Lorville, Millers, today, null),
        (Millers, Everus, today, 0.11),
    ];

    /// <summary>An insert of the rows given, their values written as SQL literals: the store is made up, so none is the player's.</summary>
    private static string Insert(string table, params object?[][] rows)
    {
        var sql = new StringBuilder($"INSERT INTO {table} VALUES ");
        sql.AppendJoin(", ", rows.Select(row => "(" + string.Join(", ", row.Select(Literal)) + ")"));
        return sql.ToString();
    }

    private static string Literal(object? value) => value switch
    {
        null => "NULL",
        string text => "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'",
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => throw new ArgumentException("not a literal", nameof(value)),
    };
}
