using System.Globalization;
using Quartermaster.Ledger;
using Quartermaster.Store.Queries;
using Quartermaster.Store.Sqlite;

namespace Quartermaster.Tests.Store;

/// <summary>The guarded read-only connection the LLM's queries run on (ADR 0025, ADR 0027, ADR 0032).</summary>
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
        _writer.Execute("CREATE TABLE runs (ship TEXT, profit REAL, outcome TEXT, hours REAL, secret TEXT)");
        _writer.Execute("INSERT INTO runs VALUES ('Cutlass', 30000, 'profit', 1.0, 'x'), ('Cutlass', 10000, 'profit', 3.0, 'y'), ('Prospector', 5000, 'profit', 1.0, 'z')");
        _writer.Execute("CREATE TABLE hidden (word TEXT)");
        _writer.Execute("INSERT INTO hidden VALUES ('a'), ('b')");
        _otherWriter = SqliteConnection.Open(_other, SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create | SqliteOpenOptions.Uri);
        _otherWriter.Execute("CREATE TABLE ships (name TEXT, cargo REAL)");
        _otherWriter.Execute("INSERT INTO ships VALUES ('Cutlass', 46)");
        _query = Open(["sum", "count", "pooled_rate", "net_auec", "net_outcome", "median", "percentile_cont", "upper"]);
    }

    public void Dispose()
    {
        _query.Dispose();
        _writer.Dispose();
        _otherWriter.Dispose();
    }

    private QueryConnection Open(IReadOnlyCollection<string> functions) => QueryConnection.Open(
        _name,
        [("universe", _other)],
        [
            "CREATE TEMP VIEW runs_view AS SELECT ship, profit AS profit_auec, outcome, hours FROM main.runs",
            "CREATE TEMP VIEW ships AS SELECT name AS ship, cargo AS cargo_scu FROM universe.ships",
            "CREATE TEMP VIEW rates AS SELECT ship, pooled_rate(profit, outcome, hours) AS rate_per_hour FROM main.runs GROUP BY ship",
        ],
        ["runs_view", "ships", "rates"],
        ["main.runs.ship", "main.runs.profit", "main.runs.outcome", "main.runs.hours", "universe.ships.name", "universe.ships.cargo"],
        functions);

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
        var rows = _query.Run("SELECT ship, pooled_rate(profit_auec, outcome, hours) AS rate_per_hour FROM runs_view GROUP BY ship ORDER BY ship", 20);

        Assert.Equal(10000.0, rows.Rows[0][1]);
        Assert.Null(rows.Columns[1].Origin);
    }

    [Fact]
    public void PooledRate_InAView_RunsWithTheSchemaNotTrusted()
    {
        var rows = _query.Run("SELECT rate_per_hour FROM rates WHERE ship = 'Cutlass'", 20);

        Assert.Equal(10000.0, rows.Rows[0][0]);
    }

    [Fact]
    public void PooledRate_IsTheLedgersPooledRate_NotTheAverageOfTheRunsRates()
    {
        var t0 = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var inFlight = new LedgerContext { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = false };
        LedgerRecord Balance(int minutes, long value) =>
            new() { Kind = LedgerKinds.Balance, Time = t0.AddMinutes(minutes), Value = value, At = inFlight, Session = t0 };
        var report = LedgerMeasures.Report(
        [
            new() { Kind = LedgerKinds.SessionStart, Time = t0, Session = t0 },
            new() { Kind = LedgerKinds.SessionInGame, Time = t0, Session = t0 },
            Balance(0, 0),
            Balance(60, 10_000),
            Balance(240, 70_000),
        ],
            TimeZoneInfo.Utc);
        var ledger = Assert.Single(report.Periods[0].ByActivity);
        Assert.Equal(2, ledger.Runs);

        var name = $"file:/qc-{Guid.NewGuid():N}?vfs=memdb";
        using var writer = SqliteConnection.Open(name, SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create | SqliteOpenOptions.Uri);
        writer.Execute("CREATE TABLE runs (profit INTEGER, outcome TEXT, hours REAL)");
        foreach (var run in report.Runs)
        {
            writer.Execute(string.Create(CultureInfo.InvariantCulture, $"INSERT INTO runs VALUES ({Math.Abs(run.Profit)}, '{Outcomes.Of(run.Profit)}', {run.Hours:R})"));
        }

        using var query = QueryConnection.Open(
            name,
            [],
            ["CREATE TEMP VIEW runs_view AS SELECT profit AS profit_auec, outcome, hours FROM main.runs"],
            ["runs_view"],
            ["main.runs.profit", "main.runs.outcome", "main.runs.hours"],
            ["pooled_rate", "avg"]);
        var rows = query.Run("SELECT pooled_rate(profit_auec, outcome, hours) AS rate_per_hour, avg(profit_auec / hours) AS mean_per_hour FROM runs_view", 20);

        Assert.Equal(ledger.Rate!.Value, (double)rows.Rows[0][0]!, 6);
        Assert.NotEqual(ledger.Rate!.Value, (double)rows.Rows[0][1]!, 6);
    }

    [Fact]
    public void PooledRate_OfNoHours_IsNull()
    {
        var rows = _query.Run("SELECT pooled_rate(profit_auec, outcome, hours) AS rate_per_hour FROM runs_view WHERE ship = 'none'", 20);

        Assert.Null(rows.Rows[0][0]);
    }

    [Theory]
    [InlineData("Vulture", 5000.0, 2500.0, "loss")]
    [InlineData("Aurora", 0.0, 0.0, "even")]
    [InlineData("Cutlass", 40000.0, 10000.0, "profit")]
    public void TheNetAggregates_SumTheSignedProfit_AndSayItsWord(string ship, double net, double rate, string word)
    {
        _writer.Execute("INSERT INTO runs VALUES ('Vulture', 8000, 'loss', 1.0, 'w'), ('Vulture', 3000, 'profit', 1.0, 'v'), ('Aurora', 2000, 'profit', 1.0, 'u'), ('Aurora', 2000, 'loss', 1.0, 't')");

        var rows = _query.Run($"SELECT net_auec(profit_auec, outcome) AS profit_auec, pooled_rate(profit_auec, outcome, hours) AS rate_per_hour, net_outcome(profit_auec, outcome) AS outcome FROM runs_view WHERE ship = '{ship}'", 20);

        Assert.Equal((net, rate, word), ((double)rows.Rows[0][0]!, (double)rows.Rows[0][1]!, (string)rows.Rows[0][2]!));
    }

    /// <summary>
    /// A rank by the aggregates' own calls puts the biggest loss last. Inside an expression in <c>ORDER BY</c> SQLite
    /// reads a name as the view's column before the select's alias, so a rank by the aliases would take one row's word.
    /// </summary>
    [Fact]
    public void TheNetAggregates_RankedByTheirSignedCalls_PutALossLast()
    {
        _writer.Execute("INSERT INTO runs VALUES ('Vulture', 3000, 'profit', 1.0, 'v'), ('Vulture', 80000, 'loss', 1.0, 'w'), ('Vulture', 3000, 'profit', 1.0, 'u')");

        var rows = _query.Run("SELECT ship, pooled_rate(profit_auec, outcome, hours) AS rate_per_hour, net_outcome(profit_auec, outcome) AS outcome FROM runs_view GROUP BY ship ORDER BY CASE net_outcome(profit_auec, outcome) WHEN 'loss' THEN -pooled_rate(profit_auec, outcome, hours) ELSE pooled_rate(profit_auec, outcome, hours) END DESC", 20);

        Assert.Equal(["Cutlass", "Prospector", "Vulture"], rows.Rows.Select(row => (string)row[0]!));
    }

    [Theory]
    [InlineData("SELECT net_auec(profit_auec, ship) AS profit_auec FROM runs_view")]
    [InlineData("SELECT pooled_rate(profit_auec, 'gain', hours) AS rate_per_hour FROM runs_view")]
    public void TheNetAggregates_WithAWordNotAnOutcome_FailTheQuery(string sql) =>
        Assert.Equal(QueryConnection.OutcomeMisused, Assert.Throws<QueryRefusedException>(() => _query.Run(sql, 20)).Message);

    [Fact]
    public void TheNetAggregates_OfNoRows_AreNull()
    {
        var rows = _query.Run("SELECT net_auec(profit_auec, outcome) AS profit_auec, net_outcome(profit_auec, outcome) AS outcome FROM runs_view WHERE ship = 'none'", 20);

        Assert.Equal([null, null], rows.Rows[0]);
    }

    [Fact]
    public void TheReadersSettings_Hold()
    {
        Assert.Equal(1, _query.Config(QueryConnection.ConfigDefensive));
        Assert.Equal(0, _query.Config(QueryConnection.ConfigLoadExtension));
        Assert.Equal(0, _query.Config(QueryConnection.ConfigTrustedSchema));
        Assert.Equal(2, _query.TempStore);
        Assert.Equal(1, _query.QueryOnly);
    }

    [Theory]
    // Reads past the views: a base table, a CTE named as a view, a column no view reads, a table no view reads.
    [InlineData("SELECT * FROM main.runs")]
    [InlineData("SELECT profit FROM main.runs")]
    [InlineData("WITH runs_view AS (SELECT secret FROM main.runs) SELECT secret FROM runs_view")]
    [InlineData("WITH ships AS (SELECT * FROM main.runs) SELECT * FROM ships")]
    [InlineData("SELECT secret FROM runs")]
    [InlineData("SELECT count(*) FROM main.hidden")]
    [InlineData("SELECT word FROM hidden")]
    [InlineData("SELECT count(*) FROM sqlite_schema")]
    [InlineData("SELECT * FROM sqlite_schema")]
    [InlineData("SELECT * FROM universe.sqlite_schema")]
    [InlineData("SELECT * FROM sqlite_temp_schema")]
    // The build's eponymous virtual tables, by name and as table-valued functions.
    [InlineData("SELECT * FROM sqlite_dbpage")]
    [InlineData("SELECT * FROM sqlite_dbpage('main')")]
    [InlineData("SELECT * FROM dbstat")]
    [InlineData("SELECT * FROM dbstat('main')")]
    [InlineData("SELECT * FROM bytecode")]
    [InlineData("SELECT * FROM bytecode('SELECT 1')")]
    [InlineData("SELECT * FROM sqlite_stmt")]
    [InlineData("SELECT * FROM carray")]
    [InlineData("SELECT * FROM carray(1, 1)")]
    [InlineData("SELECT * FROM pragma_table_info('runs')")]
    [InlineData("SELECT * FROM pragma_function_list")]
    [InlineData("SELECT * FROM json_each('[1]')")]
    [InlineData("SELECT * FROM json_tree('[1]')")]
    // Functions not named, and those never allowed.
    [InlineData("SELECT lower(ship) FROM runs_view")]
    [InlineData("SELECT load_extension('x')")]
    [InlineData("SELECT percentile(profit_auec, 50) AS p_auec FROM runs_view")]
    [InlineData("SELECT percentile_disc(profit_auec, 0.5) AS p_auec FROM runs_view")]
    [InlineData("SELECT sqlite_version()")]
    // Every statement but a SELECT.
    [InlineData("PRAGMA table_info(runs)")]
    [InlineData("PRAGMA query_only = 0")]
    [InlineData("ATTACH ':memory:' AS other")]
    [InlineData("DETACH universe")]
    [InlineData("BEGIN")]
    [InlineData("SAVEPOINT a")]
    [InlineData("CREATE TEMP TABLE t (a)")]
    [InlineData("CREATE TEMP VIEW v AS SELECT 1")]
    [InlineData("DROP VIEW runs_view")]
    [InlineData("ANALYZE")]
    [InlineData("VACUUM")]
    [InlineData("VACUUM INTO 'copy.db'")]
    [InlineData("EXPLAIN SELECT ship FROM runs_view")]
    [InlineData("EXPLAIN QUERY PLAN SELECT ship FROM runs_view")]
    [InlineData("WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n) SELECT i FROM n")]
    public void AQueryOutsideTheViews_IsRefused_WithTheFixedNote(string sql)
    {
        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run(sql, 20));

        Assert.Contains(refused.Message, new[] { QueryConnection.NotAllowed, QueryConnection.Compound });
    }

    [Theory]
    [InlineData("DELETE FROM runs_view")]
    [InlineData("INSERT INTO runs_view VALUES ('a', 1, 1)")]
    [InlineData("UPDATE runs_view SET ship = 'a'")]
    [InlineData("DELETE FROM main.runs")]
    [InlineData("INSERT INTO sqlite_dbpage VALUES (1, zeroblob(4096))")]
    public void AWrite_IsRefused(string sql)
    {
        Assert.Throws<QueryRefusedException>(() => _query.Run(sql, 20));

        using var check = _writer.Prepare("SELECT count(*) FROM runs");
        Assert.True(check.Step());
        Assert.Equal(3, check.GetInt64(0));
    }

    [Fact]
    public void AFunctionNeverAllowed_CantBeOpenedWith()
    {
        Assert.Throws<ArgumentException>(() => Open(["percentile"]));
        Assert.Throws<ArgumentException>(() => Open(["pragma_table_info"]));
    }

    [Fact]
    public void ACompoundSelect_IsRefused()
    {
        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run("SELECT profit_auec FROM runs_view UNION ALL SELECT 50000", 20));

        Assert.Equal(QueryConnection.Compound, refused.Message);
    }

    [Fact]
    public void ASecondStatement_IsRefused()
    {
        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run("SELECT ship FROM runs_view; SELECT ship FROM ships", 20));

        Assert.Equal(QueryConnection.OneStatement, refused.Message);
    }

    [Fact]
    public void NoStatement_IsRefused()
    {
        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run("-- nothing", 20));

        Assert.Equal(QueryConnection.NoStatement, refused.Message);
    }

    [Fact]
    public void AQueryOfTheMostLength_Runs_AndOneByteMore_IsRefused()
    {
        const string start = "SELECT ship FROM runs_view WHERE ship = 'Cutlass' ";
        var most = start + "--" + new string('x', QueryConnection.MostLength - start.Length - 2);

        Assert.Equal(2, _query.Run(most, 20).Count);
        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run(most + "x", 20));
        Assert.Equal(QueryConnection.TooLong, refused.Message);
    }

    [Fact]
    public void TooManyColumns_AreRefused()
    {
        var columns = string.Join(", ", Enumerable.Repeat("ship", QueryConnection.MostColumns + 1));

        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run($"SELECT {columns} FROM runs_view", 20));

        Assert.Equal(QueryConnection.TooLarge, refused.Message);
        Assert.Equal(QueryConnection.MostColumns, _query.Run($"SELECT {string.Join(", ", Enumerable.Repeat("ship", QueryConnection.MostColumns))} FROM runs_view", 20).Columns.Count);
    }

    [Fact]
    public void AWideTable_TheWriterAddsLater_DoesntStopTheQueries()
    {
        var columns = string.Join(", ", Enumerable.Range(0, QueryConnection.MostColumns * 2).Select(i => $"c{i} TEXT"));
        _writer.Execute($"CREATE TABLE wide ({columns})");

        Assert.Equal(3, _query.Run("SELECT ship FROM runs_view", 20).Count);
    }

    [Fact]
    public void ADeepExpression_IsRefused()
    {
        // Each sum nests one level deeper than the one inside it.
        static string Nested(int sums)
        {
            var nested = "hours";
            for (var i = 0; i < sums; i++)
            {
                nested = $"({nested} + 1)";
            }

            return $"SELECT {nested} AS x_hours FROM runs_view";
        }

        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run(Nested(QueryConnection.MostDepth), 20));

        Assert.Equal(QueryConnection.TooLarge, refused.Message);
        Assert.Equal(3, _query.Run(Nested(QueryConnection.MostDepth - 2), 20).Count);
    }

    [Fact]
    public void ALongQuery_IsStopped()
    {
        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run(
            "SELECT count(*) FROM runs_view a, runs_view b, runs_view c, runs_view d, runs_view e, runs_view f, runs_view g, runs_view h, runs_view i, runs_view j, runs_view k, runs_view l, runs_view m, runs_view n, runs_view o, runs_view p, runs_view q, runs_view r", 20));

        Assert.Equal(QueryConnection.TooSlow, refused.Message);
    }

    [Fact]
    public void AQuery_RunsAgain_AfterOneWasStopped()
    {
        Assert.Throws<QueryRefusedException>(() => _query.Run(
            "SELECT count(*) FROM runs_view a, runs_view b, runs_view c, runs_view d, runs_view e, runs_view f, runs_view g, runs_view h, runs_view i, runs_view j, runs_view k, runs_view l, runs_view m, runs_view n, runs_view o, runs_view p, runs_view q, runs_view r", 20));

        Assert.Equal(3, _query.Run("SELECT ship FROM runs_view", 20).Count);
    }

    [Fact]
    public void CountOfAView_IsAllowed()
    {
        var rows = _query.Run("SELECT count(*) AS runs_count FROM runs_view", 20);

        Assert.Equal(3L, rows.Rows[0][0]);
    }

    [Fact]
    public void MedianAndPercentileCont_AreAllowed()
    {
        _writer.Execute("INSERT INTO runs VALUES ('Prospector', 20000, 'profit', 1.0, 'w')");

        var rows = _query.Run("SELECT median(profit_auec) AS m_auec, percentile_cont(profit_auec, 0.25) AS q_auec FROM runs_view", 20);

        Assert.Equal(15000.0, rows.Rows[0][0]);
        Assert.Equal(8750.0, rows.Rows[0][1]);
        Assert.Equal([8750.0], rows.Quartiles!);
    }

    [Fact]
    public void PercentileCont_UnderFourValues_IsNull_AsTheLedgerGivesNoSpread()
    {
        var rows = _query.Run("SELECT percentile_cont(profit_auec, 0.25) AS q_auec, percentile_cont(profit_auec, 0.75) AS h_auec, median(profit_auec) AS m_auec FROM runs_view", 20);

        Assert.Null(rows.Rows[0][0]);
        Assert.Null(rows.Rows[0][1]);
        Assert.Equal(10000.0, rows.Rows[0][2]);
        Assert.Null(rows.Quartiles);
        Assert.True(rows.TooFew);
        Assert.False(_query.Run("SELECT percentile_cont(profit_auec, 0.25) AS q_auec FROM runs_view WHERE ship = 'none'", 20).TooFew);
    }

    [Fact]
    public void PercentileCont_LeavesNullsOut_AndCountsByGroup()
    {
        _writer.Execute("INSERT INTO runs VALUES ('Cutlass', 20000, 'profit', 1.0, 'v'), ('Cutlass', 40000, 'profit', 1.0, 'u'), ('Cutlass', NULL, NULL, 1.0, 't'), ('Prospector', NULL, NULL, 1.0, 's')");

        var rows = _query.Run("SELECT ship, percentile_cont(profit_auec, 0.75) AS h_auec FROM runs_view GROUP BY ship ORDER BY ship", 20);

        // Cutlass: 10,000, 20,000, 30,000, 40,000; Prospector: 5,000 and a null.
        Assert.Equal(32500.0, rows.Rows[0][1]);
        Assert.Null(rows.Rows[1][1]);
        Assert.Equal([32500.0], rows.Quartiles!);
        Assert.True(rows.TooFew);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.25)]
    [InlineData(0.3)]
    [InlineData(0.5)]
    [InlineData(0.75)]
    [InlineData(1.0)]
    public void PercentileCont_OverFourValuesOrMore_IsSqlitesOwn(double fraction)
    {
        _writer.Execute("INSERT INTO runs VALUES ('Cutlass', 12000, 'profit', 1.0, 'v'), ('Cutlass', 41000, 'profit', 1.0, 'u'), ('Cutlass', 7000, 'profit', 1.0, 't')");
        var sql = string.Create(CultureInfo.InvariantCulture, $"SELECT percentile_cont(profit, {fraction}) FROM main.runs");
        using var own = _writer.Prepare(sql);
        Assert.True(own.Step());

        var rows = _query.Run(sql.Replace("profit", "profit_auec", StringComparison.Ordinal).Replace("main.runs", "runs_view", StringComparison.Ordinal), 20);

        Assert.Equal(own.GetDouble(0), (double)rows.Rows[0][0]!, 9);
        Assert.Equal(fraction is 0.25 or 0.75, rows.Quartiles is not null);
    }

    [Theory]
    [InlineData("SELECT percentile_cont(profit_auec, 2) AS q_auec FROM runs_view")]
    [InlineData("SELECT percentile_cont(profit_auec, 'a') AS q_auec FROM runs_view")]
    [InlineData("SELECT percentile_cont(ship, 0.25) AS q_auec FROM runs_view")]
    [InlineData("SELECT percentile_cont(profit_auec, hours / 4) AS q_auec FROM runs_view")]
    [InlineData("SELECT percentile_cont(profit_auec * 1e308 * 10, 0.25) AS q_auec FROM runs_view")]
    public void PercentileCont_Misused_FailsAsSqlitesOwnWould(string sql)
    {
        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run(sql, 20));

        Assert.Equal(QueryConnection.PercentileMisused, refused.Message);
    }

    [Fact]
    public void PercentileCont_IsNoWindowFunction_AndSaysSo()
    {
        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run("SELECT percentile_cont(profit_auec, 0.25) OVER () AS q_auec FROM runs_view", 20));

        Assert.Contains("window function", refused.Message, StringComparison.Ordinal);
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

    [Fact]
    public void AnUnknownName_GivesSqlitesMessage()
    {
        var refused = Assert.Throws<QueryRefusedException>(() => _query.Run("SELECT colour FROM runs_view", 20));

        Assert.Contains("no such column: colour", refused.Message, StringComparison.Ordinal);
    }
}
