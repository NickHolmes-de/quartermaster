using Quartermaster.Store.Queries;
using Quartermaster.Store.Sqlite;

namespace Quartermaster.Tests.Store;

/// <summary>The guarded read-only connection the LLM's queries run on (ADR 0025, ADR 0027; the spike of #391).</summary>
public sealed class QueryConnectionTests : IDisposable
{
    private readonly string _name = $"file:/qc-{Guid.NewGuid():N}?vfs=memdb";
    private readonly string _other = $"file:/qc-{Guid.NewGuid():N}?vfs=memdb";
    private readonly SqliteConnection _writer;
    private readonly SqliteConnection _otherWriter;
    private readonly QueryConnection _query;

    public QueryConnectionTests()
    {
        _writer = SqliteConnection.Open(_name, SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create | SqliteOpenOptions.Uri);
        _writer.Execute("CREATE TABLE runs (ship TEXT, profit REAL, hours REAL, secret TEXT)");
        _writer.Execute("INSERT INTO runs VALUES ('Cutlass', 30000, 1.0, 'x'), ('Cutlass', 10000, 3.0, 'y'), ('Prospector', 5000, 1.0, 'z')");
        _otherWriter = SqliteConnection.Open(_other, SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create | SqliteOpenOptions.Uri);
        _otherWriter.Execute("CREATE TABLE ships (name TEXT, cargo REAL)");
        _otherWriter.Execute("INSERT INTO ships VALUES ('Cutlass', 46)");
        _query = QueryConnection.Open(
            _name,
            [("universe", _other)],
            [
                "CREATE TEMP VIEW runs_view AS SELECT ship, profit AS profit_auec, hours FROM main.runs",
                "CREATE TEMP VIEW ships AS SELECT name AS ship, cargo AS cargo_scu FROM universe.ships",
            ],
            ["runs_view", "ships"],
            ["main.runs.ship", "main.runs.profit", "main.runs.hours", "universe.ships.name", "universe.ships.cargo"],
            ["sum", "count", "pooled_rate", "median"]);
    }

    public void Dispose()
    {
        _query.Dispose();
        _writer.Dispose();
        _otherWriter.Dispose();
    }

    [Fact]
    public void AView_IsRead_WithItsColumnsOrigin()
    {
        var rows = _query.Run("SELECT ship, profit_auec FROM runs_view WHERE ship = 'Prospector'", 20);

        Assert.Equal(1, rows.Count);
        Assert.Equal("Prospector", rows.Rows[0][0]);
        Assert.Equal(5000.0, rows.Rows[0][1]);
        Assert.Equal(new SqliteColumnOrigin("main", "runs", "profit"), rows.Columns[1].Origin);
    }

    [Fact]
    public void AnAttachedSchemasView_IsRead()
    {
        var rows = _query.Run("SELECT r.ship, s.cargo_scu FROM runs_view r JOIN ships s ON s.ship = r.ship", 20);

        Assert.Equal(2, rows.Count);
        Assert.Equal(new SqliteColumnOrigin("universe", "ships", "cargo"), rows.Columns[1].Origin);
    }

    [Fact]
    public void PooledRate_IsTheProfitOverTheHours()
    {
        var rows = _query.Run("SELECT ship, pooled_rate(profit_auec, hours) AS rate_per_hour FROM runs_view GROUP BY ship ORDER BY ship", 20);

        Assert.Equal(10000.0, rows.Rows[0][1]);
        Assert.Null(rows.Columns[1].Origin);
    }

    [Theory]
    [InlineData("SELECT * FROM main.runs")]
    [InlineData("WITH runs_view AS (SELECT secret FROM main.runs) SELECT secret FROM runs_view")]
    [InlineData("WITH ships AS (SELECT * FROM main.runs) SELECT * FROM ships")]
    [InlineData("SELECT secret FROM runs")]
    [InlineData("SELECT count(*) FROM sqlite_schema")]
    [InlineData("SELECT * FROM sqlite_schema")]
    [InlineData("SELECT * FROM sqlite_temp_schema")]
    [InlineData("SELECT * FROM pragma_table_info('runs')")]
    [InlineData("SELECT * FROM sqlite_dbpage")]
    [InlineData("SELECT * FROM dbstat")]
    [InlineData("SELECT * FROM json_each('[1]')")]
    [InlineData("SELECT upper(ship) FROM runs_view")]
    [InlineData("SELECT load_extension('x')")]
    [InlineData("PRAGMA table_info(runs)")]
    [InlineData("ATTACH ':memory:' AS other")]
    [InlineData("DELETE FROM runs_view")]
    [InlineData("CREATE TEMP TABLE t (a)")]
    public void AQueryOutsideTheViews_IsRefused(string sql)
    {
        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run(sql, 20));

        Assert.NotEmpty(refused.Message);
    }

    [Fact]
    public void ACompoundSelect_IsRefused()
    {
        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run("SELECT profit_auec FROM runs_view UNION ALL SELECT 50000", 20));

        Assert.Equal(QueryConnection.Compound, refused.Message);
    }

    [Fact]
    public void ALongQuery_IsStopped()
    {
        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run(
            "SELECT count(*) FROM runs_view a, runs_view b, runs_view c, runs_view d, runs_view e, runs_view f, runs_view g, runs_view h, runs_view i, runs_view j, runs_view k, runs_view l, runs_view m, runs_view n, runs_view o, runs_view p, runs_view q, runs_view r", 20));

        Assert.Equal(QueryConnection.TooSlow, refused.Message);
    }

    [Fact]
    public void CountOfAView_IsAllowed()
    {
        var rows = _query.Run("SELECT count(*) AS runs_count FROM runs_view", 20);

        Assert.Equal(3L, rows.Rows[0][0]);
    }

    [Fact]
    public void TheRows_AreBounded_AndAllCounted()
    {
        var rows = _query.Run("SELECT ship FROM runs_view", 2);

        Assert.Equal(2, rows.Rows.Count);
        Assert.Equal(3, rows.Count);
    }

    [Fact]
    public void ASyntaxError_GivesSqlitesMessage()
    {
        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run("SELEC ship FROM runs_view", 20));

        Assert.Contains("syntax error", refused.Message, StringComparison.Ordinal);
    }
}
