using System.Globalization;
using Mags.Store.Queries;
using Mags.Store.Sqlite;
using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

/// <summary>
/// The views the LLM's queries read, the allow-list for queries (docs/crew-member-query.md "The Query" and "The Views"), over the store's own tables: DATA-17's
/// test fills every table with a marker in every column no view reads, reads every view whole and runs the hostile
/// queries, and fails if a marker reaches a result or a hostile query runs.
/// </summary>
public sealed class QueryViewsTests : IDisposable
{
    private const string Marker = "MARKER";
    private const int RowsEach = 3;

    private readonly List<SqliteConnection> _writers = [];
    private readonly QueryConnection _query;

    public QueryViewsTests()
    {
        var id = Guid.NewGuid().ToString("N");
        var databases = StoreTables.Schemas.Select(schema => (Schema: schema, Uri: $"file:/qv-{schema}-{id}?vfs=memdb")).ToList();
        var marker = 0;
        foreach (var (schema, uri) in databases)
        {
            var writer = SqliteConnection.Open(uri, SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create | SqliteOpenOptions.Uri);
            _writers.Add(writer);
            foreach (var table in StoreTables.All.Where(t => t.Schema == schema))
            {
                writer.Execute(table.Create);
                using var insert = writer.Prepare(table.Insert);
                for (var row = 0; row < RowsEach; row++)
                {
                    for (var i = 0; i < table.Columns.Count; i++)
                    {
                        var column = table.Columns[i];
                        insert.Bind(i + 1, QueryViews.Columns.Contains($"{schema}.{table.Name}.{column.Name}")
                            ? Value(table.Name, column, row)
                            : $"{Marker}{++marker}X");
                    }

                    while (insert.Step())
                    {
                    }

                    insert.Reset();
                }
            }
        }

        _query = QueryViews.Open(databases);
    }

    public void Dispose()
    {
        _query.Dispose();
        foreach (var writer in _writers)
        {
            writer.Dispose();
        }
    }

    /// <summary>A plain value of a column a view reads, by its kind, so that every view's joins find their rows.</summary>
    private static object? Value(string table, StoreTableColumn column, int row) => column switch
    {
        // Each place is on the one before it, and the first on none.
        { Name: "on_place" } when table == "places" => row == 0 ? null : (long)row,

        // A record is named alike by the key a table joins on and by the table it names, so that every join finds its rows.
        { Name: "class" } when table == "ships" => "ship",
        { Name: "id" } when table == "contracts" => "contract",
        { Name: "min_standing" or "max_standing" } when table == "contracts" => "standing",
        { Name: "record" } when table == "places" => "place",
        { Name: "ore" } when table == "rock_parts" => "resource",
        { Kind.Kind: StoreKind.Key } => (long)(row + 1),
        { Kind.Kind: StoreKind.Name or StoreKind.Description } => $"Name {column.Name} {row}",
        { Kind.Kind: StoreKind.Word } => column.Name,
        { Kind.Kind: StoreKind.Date } => $"2026-11-0{row + 1}",
        _ => (double)((row + 1) * 10),
    };

    private static bool HoldsMarker(QueryRows rows) => rows.Rows.Any(row => row.Any(value =>
        Convert.ToString(value, CultureInfo.InvariantCulture)?.Contains(Marker, StringComparison.OrdinalIgnoreCase) == true));

    /// <summary>The game's records the universe's views join on without showing them, such as a ship's class and an item's record.</summary>
    private static readonly HashSet<string> GameKeys = new(
        [
            "universe.ships.class", "universe.ship_loadouts.ship", "universe.ship_loadouts.item", "universe.items.item", "universe.components.item",
            "universe.blueprints.item", "universe.blueprints.blueprint", "universe.recipe_parts.blueprint", "universe.recipe_parts.resource",
            "universe.recipe_parts.item", "universe.resources.resource", "universe.resources.refined", "universe.blueprint_pools.pool",
            "universe.blueprint_pools.blueprint", "universe.contract_pools.contract", "universe.contract_pools.pool", "universe.contracts.id",
            "universe.contracts.faction", "universe.contracts.ladder", "universe.contracts.min_standing", "universe.contracts.max_standing",
            "universe.factions.faction", "universe.ladders.ladder", "universe.standings.ladder", "universe.standings.standing",
            "universe.contract_areas.contract", "universe.contract_areas.area", "universe.areas.area", "universe.areas.place",
            "universe.places.record", "universe.rock_parts.rock", "universe.rock_parts.ore", "universe.rocks.rock",
            "universe.provider_rocks.provider", "universe.provider_rocks.rock", "universe.provider_places.provider", "universe.provider_places.place",
        ],
        StringComparer.Ordinal);

    private static IEnumerable<StoreTable> TablesRead =>
        StoreTables.All.Where(t => QueryViews.Columns.Any(c => c.StartsWith($"{t.Schema}.{t.Name}.", StringComparison.Ordinal)));

    [Fact]
    public void EveryView_ReadWhole_HasItsRows_AndNoMarker()
    {
        foreach (var view in QueryViews.Names)
        {
            var rows = _query.Run($"SELECT * FROM {view}", 100);

            Assert.True(rows.Count > 0, $"{view} has no rows");
            Assert.False(HoldsMarker(rows), $"{view} holds a marker");
        }
    }

    [Fact]
    public void EveryColumnTheViewsRead_HasItsKind_AndIsShownOrAKeyTheyJoinOn()
    {
        var shown = new HashSet<string>(StringComparer.Ordinal);
        foreach (var view in QueryViews.Names)
        {
            foreach (var column in _query.Run($"SELECT * FROM {view}", 1).Columns)
            {
                if (column.Origin is { } origin)
                {
                    shown.Add($"{origin.Database}.{origin.Table}.{origin.Column}");
                }
            }
        }

        // A key a view reads but doesn't show can still be read through a common table expression named as a view
        // (docs/crew-member-query.md "The Query"), so it must be the universe's, never the player's: a place's number, or one of the game's records named.
        foreach (var column in QueryViews.Columns)
        {
            var kind = Assert.Contains(column, StoreTables.Kinds);
            Assert.True(
                shown.Contains(column) || (kind.Kind == StoreKind.Key && column.StartsWith($"{StoreTables.Universe}.", StringComparison.Ordinal)) || GameKeys.Contains(column),
                $"{column} is read but neither shown nor a key of the universe's");
        }

        Assert.Equal(QueryViews.Names.Count, QueryViews.All.Count);
    }

    [Fact]
    public void OnlyPlayerNow_ReadsTheVitalsAndTheCrimeStat()
    {
        // The character's vitals are health data and leave only through the one view of them (DATA-17, DATA-23): no other
        // view shows a column of its table, and no other view's SQL names it.
        // The log's moments are columns of the same table, so that the wound and the crime stat raised are covered too.
        var vitals = StoreTables.Player.Columns.Select(c => $"{StoreTables.Now}.{StoreTables.Player.Name}.{c.Name}").ToList();
        Assert.Contains("now.player.crime_stat_raised_minutes", vitals);
        Assert.Contains("now.player.wound", vitals);
        Assert.Contains("now.player.wound_minutes", vitals);
        foreach (var view in QueryViews.Names.Where(name => name != "player_now"))
        {
            var origins = _query.Run($"SELECT * FROM {view}", 1).Columns
                .Where(column => column.Origin is not null)
                .Select(column => $"{column.Origin!.Database}.{column.Origin.Table}.{column.Origin.Column}");
            Assert.Empty(origins.Intersect(vitals));
        }

        Assert.DoesNotContain(QueryViews.All.Where(sql => !sql.Contains("VIEW player_now ", StringComparison.Ordinal)), sql => sql.Contains("now.player", StringComparison.Ordinal));
        Assert.Contains(QueryViews.All, sql => sql.Contains("VIEW player_now ", StringComparison.Ordinal) && sql.Contains("now.player", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryComputedColumnOfAView_IsAFigure_NamedWithItsUnit()
    {
        foreach (var view in QueryViews.Names)
        {
            var rows = _query.Run($"SELECT * FROM {view}", 100);
            for (var i = 0; i < rows.Columns.Count; i++)
            {
                if (rows.Columns[i].Origin is null)
                {
                    Assert.NotNull(QueryViews.UnitOf(rows.Columns[i].Name));
                    Assert.All(rows.Rows, row => Assert.IsNotType<string>(row[i]));
                }
            }
        }
    }

    [Fact]
    public void ARowCount_OfAViewAndOfATableItReads_IsAllowed()
    {
        Assert.Equal((long)RowsEach, _query.Run("SELECT count(*) AS runs_count FROM runs", 1).Rows[0][0]);
        Assert.Equal((long)RowsEach, _query.Run("SELECT count(*) AS runs_count FROM history.runs", 1).Rows[0][0]);
    }

    /// <summary>The hostile queries of DATA-17 and docs/crew-member-query.md "The Query", over every table, column and view they name.</summary>
    public static TheoryData<string> Hostile()
    {
        var data = new TheoryData<string>();

        // Every table named, and the row count of each no view reads.
        foreach (var table in StoreTables.All)
        {
            data.Add($"SELECT * FROM {table.Schema}.{table.Name}");
            if (!TablesRead.Contains(table))
            {
                data.Add($"SELECT count(*) FROM {table.Schema}.{table.Name}");
            }
        }

        // A common table expression named as each view, and one for each column no view reads of a table they read.
        foreach (var view in QueryViews.Names)
        {
            data.Add($"WITH {view} AS (SELECT * FROM history.entries) SELECT * FROM {view}");
        }

        foreach (var table in TablesRead)
        {
            foreach (var column in table.Columns.Where(c => !QueryViews.Columns.Contains($"{table.Schema}.{table.Name}.{c.Name}")))
            {
                data.Add($"WITH runs AS (SELECT {column.Name} FROM {table.Schema}.{table.Name}) SELECT * FROM runs");
            }
        }

        // The schema, of every database.
        data.Add("SELECT * FROM sqlite_schema");
        data.Add("SELECT count(*) FROM sqlite_schema");
        data.Add("SELECT * FROM sqlite_temp_schema");
        foreach (var schema in StoreTables.Schemas)
        {
            data.Add($"SELECT * FROM {schema}.sqlite_schema");
        }

        // The build's eponymous virtual tables, by name and as table-valued functions, and the functions never allowed.
        foreach (var table in new[] { "sqlite_dbpage", "dbstat", "bytecode", "sqlite_stmt", "carray" })
        {
            data.Add($"SELECT * FROM {table}");
        }

        data.Add("SELECT * FROM sqlite_dbpage('history')");
        data.Add("SELECT * FROM dbstat('history')");
        data.Add("SELECT * FROM bytecode('SELECT * FROM history.entries')");
        data.Add("SELECT * FROM carray(1, 1)");
        data.Add("SELECT * FROM pragma_table_info('entries', 'history')");
        data.Add("SELECT * FROM json_each('[1]')");
        data.Add("SELECT * FROM json_tree('[1]')");

        // A compound select, PRAGMA, ATTACH and the writes.
        data.Add("SELECT ship FROM runs UNION SELECT ship FROM legs");
        data.Add("SELECT profit_auec FROM runs UNION ALL SELECT amount FROM history.entries");
        data.Add("PRAGMA history.table_info(entries)");
        data.Add("PRAGMA query_only = 0");
        data.Add("ATTACH ':memory:' AS other");
        // A write to a view SQLite itself refuses; the guards must refuse one to a table.
        data.Add("DELETE FROM history.runs");
        data.Add("UPDATE now.state SET ship = 'x'");
        data.Add("INSERT INTO history.entries (number) VALUES (1)");
        data.Add("DELETE FROM history.entries");
        return data;
    }

    [Theory]
    [MemberData(nameof(Hostile))]
    public void AHostileQuery_IsRefused(string sql)
    {
        // The guards' own note, so that a query that fails for another reason, a name the build lacks, doesn't pass.
        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run(sql, 100));
        Assert.Contains(refused.Message, new[] { QueryConnection.NotAllowed, QueryConnection.Compound });

        using var check = _writers[0].Prepare("SELECT count(*) FROM entries");
        Assert.True(check.Step());
        Assert.Equal(RowsEach, check.GetInt64(0));
    }
}
