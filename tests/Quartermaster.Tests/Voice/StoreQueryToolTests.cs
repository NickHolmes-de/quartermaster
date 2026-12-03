using System.Text.Json;
using Quartermaster.ConsoleCommands;
using Quartermaster.Logging;
using Quartermaster.Voice.Llm;
using Quartermaster.Voice.Phrases;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Tests.Voice;

/// <summary>
/// A query's result shaped as a tool's result (ADR 0025): each value cleaned or rounded by its kind, the bounds, and the
/// rule on the query's own numbers, over the made-up store.
/// </summary>
public sealed class StoreQueryToolTests : IDisposable
{
    private static readonly FixedTime Clock = new(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
    private const string Today = "2026-12-02";

    private readonly MadeUpStore _store = new(Clock);

    public void Dispose() => _store.Dispose();

    private StoreQueryRun Run(string sql)
    {
        var run = _store.Tool.Run(sql);
        Assert.Null(run.Refused);
        return run;
    }

    private static List<List<string?>> Rows(StoreQueryRun run)
    {
        using var json = JsonDocument.Parse(run.Json);
        return [.. json.RootElement.GetProperty("rows").EnumerateArray().Select(r => r.EnumerateArray().Select(v => v.GetString()).ToList())];
    }

    private static string Cell(StoreQueryRun run) => Assert.Single(Assert.Single(Rows(run)))!;

    private static NumberCheck CheckOf(StoreQueryRun run)
    {
        var check = new NumberCheck();
        check.AllowValues(run.Allowed);
        check.AllowNames(run.Names);
        return check;
    }

    [Fact]
    public void APlainColumn_TakesItsTablesKind_ThroughAViewAndAnAlias()
    {
        // profit_auec is the view's name for history.runs.profit; "takings" has no unit, and "boat" names no name.
        var run = Run("SELECT profit_auec AS takings, ship AS boat FROM runs WHERE activity = 'trade'");

        Assert.Equal(["8,450", "Cutlass Black"], Assert.Single(Rows(run)));
        Assert.Equal(["Cutlass Black"], run.Names);
        Assert.DoesNotContain("Cutlass Black", run.Allowed);
    }

    [Fact]
    public void APlainColumn_ReadThroughAViewOfAnotherName_KeepsItsKind()
    {
        // stops.stop is history.legs.to_stop, a name.
        var run = Run($"SELECT stop AS somewhere FROM stops WHERE day = '{Today}' ORDER BY somewhere LIMIT 1");

        Assert.Equal(["Everus Harbor"], run.Names);
    }

    [Theory]
    [InlineData("SELECT sum(profit_auec) AS mined_auec FROM runs WHERE activity = 'mining'", "55,000")]
    [InlineData("SELECT pooled_rate(profit_auec, hours) AS mined_per_hour FROM runs WHERE activity = 'mining'", "15,700")]
    [InlineData("SELECT sum(hours) AS mined_hours FROM runs WHERE activity = 'mining'", "3.5")]
    [InlineData("SELECT max(hydrogen_share) AS most_share FROM legs", "14%")]
    [InlineData("SELECT sum(quantity_scu) AS parts_scu FROM recipe_parts", "24")]
    [InlineData("SELECT count(*) AS leg_count FROM legs", "14")]
    public void AComputedColumn_IsRoundedByItsNamesEnding(string sql, string expected) =>
        Assert.Equal(expected, Cell(Run(sql)));

    [Fact]
    public void AComputedColumn_InKilometres_IsRoundedAsADistance()
    {
        var plain = Cell(Run("SELECT distance_km FROM distances WHERE from_place = 'Lorville' AND to_place = 'Everus Harbor'"));
        var computed = Cell(Run("SELECT max(distance_km) AS far_km FROM distances WHERE from_place = 'Lorville' AND to_place = 'Everus Harbor'"));

        Assert.Equal(plain, computed);
        Assert.Equal(Figures.Kilometres(Math.Sqrt(1e12 + 1.96e12)), computed);
    }

    [Theory]
    [InlineData("SELECT lower(ship) AS ship_count FROM runs", "gave text")]
    [InlineData("SELECT sum(profit_auec) AS takings FROM runs", "has no unit")]
    public void AComputedColumn_WithTextOrNoUnit_IsAnError(string sql, string note)
    {
        var run = _store.Tool.Run(sql);

        Assert.Contains(note, run.Refused, StringComparison.Ordinal);
        Assert.Empty(run.Allowed);
        Assert.Empty(run.Names);
    }

    [Fact]
    public void AResult_HoldsAtMostTwentyRows_AndCountsThemAll()
    {
        var run = Run("SELECT from_place, to_place, distance_km FROM distances");

        Assert.Equal(StoreQueryTool.MostRows, Rows(run).Count);
        using var json = JsonDocument.Parse(run.Json);
        Assert.Equal("121", json.RootElement.GetProperty("count").GetString());
        Assert.Equal("101", json.RootElement.GetProperty("more").GetString());
        Assert.Contains("121", run.Allowed);
        Assert.Contains("101", run.Allowed);
    }

    [Fact]
    public void AResult_LeavesOutRowsUntilItFitsItsBytes_AndKeepsOnlyTheirNames()
    {
        var columns = string.Join(", ", Enumerable.Repeat("a.place", 32));
        var run = Run($"SELECT {columns} FROM places a, places b, places c WHERE a.place = 'Green Glade Station'");

        var kept = Rows(run).Count;
        Assert.InRange(kept, 1, StoreQueryTool.MostRows - 1);
        Assert.True(run.Json.Length <= StoreQueryTool.MostBytes);
        using var json = JsonDocument.Parse(run.Json);
        Assert.Equal("121", json.RootElement.GetProperty("count").GetString());
        Assert.Equal((121 - kept).ToString(System.Globalization.CultureInfo.InvariantCulture), json.RootElement.GetProperty("more").GetString());
        Assert.Equal(kept * 32, run.Names.Count);
    }

    [Theory]
    [InlineData("SELECT 50000 AS profit_auec")]
    [InlineData("SELECT -50000 AS profit_auec")]
    [InlineData("SELECT 50_000 AS profit_auec")]
    [InlineData("SELECT 5e4 AS profit_auec")]
    [InlineData("SELECT 0xC350 AS profit_auec")]
    [InlineData("SELECT CAST('50000' AS INTEGER) AS profit_auec")]
    [InlineData("SELECT CAST(X'3530303030' AS INTEGER) AS profit_auec")]
    [InlineData("SELECT 49999.6 AS profit_auec")]
    [InlineData("SELECT 0.5 AS left_share")]
    [InlineData("SELECT CAST('5' || '0000' AS INTEGER) AS profit_auec")]
    [InlineData("SELECT CAST(5 || 0000 AS INTEGER) AS profit_auec")]
    [InlineData("SELECT CAST(X'35' || X'30303030' AS INTEGER) AS profit_auec")]
    public void AComputedValue_TheQueryWrote_IsSentButNotAllowed(string sql)
    {
        var run = Run(sql);

        Assert.NotNull(Cell(run));
        Assert.Equal(["1"], run.Allowed);
        Assert.False(CheckOf(run).Passes($"You made {Cell(run)}."));
    }

    [Fact]
    public void AComputedValue_TheStoreWorkedOut_IsAllowed()
    {
        var run = Run("SELECT sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining'");

        Assert.True(CheckOf(run).Passes("Mining made 55,000."));
    }

    [Fact]
    public void AComputedValue_EqualToAFilterTheQueryWrote_IsNotAllowed()
    {
        // The three mining runs are 3, 7 and 8: the count is 3, which the query wrote as a run's number.
        var run = Run("SELECT count(*) AS run_count, sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining' OR run = 3");

        Assert.Equal(["3", "55,000"], Assert.Single(Rows(run)));
        Assert.False(CheckOf(run).Passes("You did 3 mining runs."));
        Assert.True(CheckOf(run).Passes("They made 55,000."));
    }

    [Fact]
    public void AColumnsName_AllowsNoNumber()
    {
        var run = Run("SELECT profit_auec AS \"50000_auec\" FROM runs WHERE activity = 'trade'");

        Assert.True(CheckOf(run).Passes("The trade run made 8,450."));
        Assert.False(CheckOf(run).Passes("The trade run made 50,000."));
    }

    [Fact]
    public void APlainColumn_FilteredOn_IsStillAllowed()
    {
        var run = Run($"SELECT DISTINCT day FROM stops WHERE day = '{Today}'");

        Assert.True(CheckOf(run).Passes($"You were out on {Today}."));
    }

    [Fact]
    public void ACount_FilteredOnADateWithItsNumber_IsStillAllowed()
    {
        // Two runs today, the 2nd: the date's day is no number the query wrote.
        var run = Run($"SELECT count(*) AS run_count FROM runs WHERE day = '{Today}'");

        Assert.Equal("2", Cell(run));
        Assert.True(CheckOf(run).Passes("You did 2 runs today."));
    }

    [Theory]
    [InlineData("SELECT 50000", new[] { 50000d })]
    [InlineData("SELECT -50000", new[] { 50000d })]
    [InlineData("SELECT 1.5e3, .25, 7.", new[] { 1500d, 0.25, 7d })]
    [InlineData("SELECT 50_000, 0xC350, 0x_10", new[] { 50000d, 16d })]
    [InlineData("SELECT x -- 12\n FROM t /* 34 */ WHERE y = 5", new[] { 5d })]
    [InlineData("SELECT t1.a FROM t1, b2c", new double[0])]
    [InlineData("SELECT 'a 12 b', \"col 34\", [56], `78`", new[] { 12d, 34d, 56d, 78d })]
    [InlineData("SELECT 'it''s 9'", new[] { 9d })]
    [InlineData("WHERE day = '2026-12-03' AND month = '2026-11'", new[] { 2026d })]
    [InlineData("SELECT X'3530303030', x'31'", new[] { 50000d, 1d })]
    [InlineData("SELECT max(x) FROM t", new double[0])]
    [InlineData("SELECT '12", new[] { 12d })]
    public void QueryNumbers_ReadsTheNumbersTheSqlWrites(string sql, double[] expected)
    {
        var written = QueryNumbers.Of(sql);

        Assert.Equal(expected.Order(), written.Sizes.Order());
        Assert.False(written.Joins);
    }

    [Theory]
    [InlineData("SELECT 'a' || 'b'", true)]
    [InlineData("SELECT 'a||b', \"c||d\" -- ||\n /* || */", false)]
    public void QueryNumbers_FindsAJoinOutsideStringsAndComments(string sql, bool joins) =>
        Assert.Equal(joins, QueryNumbers.Of(sql).Joins);

    [Fact]
    public async Task Ask_AnAnswerWithAFigureTheQueryWrote_IsCut_AndAnActionBesideItIsNotCarriedOut()
    {
        var llm = new FakeLlmClient();
        var keys = new FakeKeyStore { Keys = { ["anthropic"] = "sk-ant-api03-key000000000000" } };
        using var logText = new StringWriter();
        var log = new AppLog(logText, TimeProvider.System, profile: null);
        var said = new List<object>();
        var carried = new List<IReadOnlyList<FixedPhrase>>();
        var ledger = new FakeLedgerQueries();
        var answers = new Answers(
            new LlmSender(llm, keys, TimeProvider.System, log),
            ledger,
            new FakePlaceQueries(),
            new FakeGameReadings(),
            new ExchangeBudget(TimeProvider.System),
            saying => said.Add(saying.Value!),
            (phrases, _) => carried.Add(phrases),
            TimeProvider.System,
            log,
            store: _store.Tool);
        llm.Call(("query", """{"sql": "SELECT 50000 AS profit_auec"}"""), ("game_action", """{"action": "eject"}"""));
        llm.Answer("You made 50,000.");

        await answers.AskAsync("what did I make, and eject", TestContext.Current.CancellationToken);

        Assert.Empty(carried);
        Assert.Equal("command_on_its_own", Assert.IsType<ClipSaying>(said[0]).Clip);
        Assert.Equal("couldnt_check", Assert.IsType<ClipSaying>(said[^1]).Clip);
        Assert.Empty(said.OfType<TextSaying>());
        var result = llm.Requests[1].Messages[^1].Content.Select(b => b.Value).OfType<ToolResultBlock>().First();
        Assert.False(result.IsError);
        Assert.Contains("50,000", result.Text(), StringComparison.Ordinal);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
