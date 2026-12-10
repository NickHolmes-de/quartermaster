using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

/// <summary>
/// Which of a query's result columns is one call of a function that gives a store's name (docs/crew-member-query.md "The Query"): only the call
/// itself, with an alias at most, and none where the columns can't be told apart.
/// </summary>
public sealed class QueryColumnsTests
{
    private static readonly HashSet<string> Named = new(["place_named"], StringComparer.OrdinalIgnoreCase);

    [Theory]
    [InlineData("SELECT place_named('a')", "yes")]
    [InlineData("SELECT place_named('a') AS place", "yes")]
    [InlineData("SELECT PLACE_NAMED('a') place", "yes")]
    [InlineData("SELECT place_named('a, b') AS \"the place\", kind FROM places", "yes,no")]
    [InlineData("SELECT DISTINCT kind, place_named(lower('x' || 'y')) AS place FROM places WHERE place = place_named('z')", "no,yes")]
    [InlineData("WITH runs AS (SELECT place_named('x') AS p) SELECT -- place_named('a'),\n place_named('b') /* , x */ FROM runs", "yes")]
    [InlineData("SELECT place_named('a') || ''", "no")]
    [InlineData("SELECT 'at ' || place_named('a') AS place", "no")]
    [InlineData("SELECT lower(place_named('a')) AS place", "no")]
    [InlineData("SELECT CASE WHEN 1 THEN place_named('a') END AS place", "no")]
    [InlineData("SELECT place_named('a') ISNULL", "no")]
    [InlineData("SELECT place_named('a') COLLATE nocase AS place", "no")]
    [InlineData("SELECT place_named('a') = 'x' AS same_count", "no")]
    [InlineData("SELECT \"place_named\"('a')", "no")]
    [InlineData("SELECT place FROM (SELECT place_named('a') AS place)", "no")]
    public void NameCalls_AreOnlyTheCallItself(string sql, string expected)
    {
        Assert.Equal(expected.Split(',').Select(e => e == "yes"), QueryColumns.NameCalls(sql, Named));
    }

    [Theory]
    [InlineData("SELECT *, place_named('a') FROM places")]
    [InlineData("SELECT p.*, place_named('a') FROM places p")]
    [InlineData("VALUES (place_named('a'))")]
    public void NameCalls_AreNone_WhereTheColumnsCantBeToldApart(string sql)
    {
        Assert.Empty(QueryColumns.NameCalls(sql, Named));
    }

    [Fact]
    public void NameCalls_AreNone_WithNoFunctionThatGivesAName()
    {
        Assert.Empty(QueryColumns.NameCalls("SELECT place_named('a')", new HashSet<string>()));
    }

    [Theory]
    [InlineData("SELECT run, net_auec(profit_auec, outcome) AS profit_auec FROM runs ORDER BY run DESC LIMIT 3", "run")]
    [InlineData("SELECT count(*) AS run_count, r.ship AS name FROM runs r", "r.ship")]
    [InlineData("SELECT \"ship\" FROM runs ORDER BY SUM(hours)", "\"ship\"")]
    [InlineData("SELECT *, count(*) AS run_count FROM runs", "*")]
    [InlineData("SELECT ship, max(hours) AS hours, min(hours) AS least_hours FROM runs", "ship")]
    [InlineData("WITH t AS (SELECT ship, net_auec(profit_auec, outcome) AS profit_auec FROM runs) SELECT ship, profit_auec FROM t", "ship")]
    [InlineData("SELECT ship FROM (SELECT ship, sum(hours) AS hours FROM runs) WHERE hours > 1", "ship")]
    public void BareColumnBesideFold_ASelectFoldingWithNoGroupBy_GivesItsBareColumn(string sql, string bare)
    {
        Assert.Equal(bare, QueryColumns.BareColumnBesideFold(sql, QueryViews.Aggregates));
    }

    [Theory]
    [InlineData("SELECT stop, net_auec(profit_auec, outcome) AS profit_auec FROM runs GROUP BY stop")]
    [InlineData("SELECT stop, net_auec(profit_auec, outcome) AS profit_auec FROM runs group\nby stop")]
    [InlineData("SELECT net_auec(profit_auec, outcome) AS profit_auec, net_outcome(profit_auec, outcome) AS outcome FROM runs")]
    [InlineData("SELECT ship, max(profit_auec) AS profit_auec FROM runs")]
    [InlineData("SELECT ship, max(hours) AS hours FROM runs ORDER BY max(hours) DESC")]
    [InlineData("SELECT ship, max(hours, 1) AS hours FROM runs")]
    [InlineData("SELECT ship, sum(hours) OVER () AS hours FROM runs")]
    [InlineData("SELECT ship, count(*) FILTER (WHERE hours > 1) OVER () AS run_count FROM runs")]
    [InlineData("SELECT (SELECT ship FROM runs ORDER BY run DESC LIMIT 1) AS ship, count(*) AS run_count FROM runs")]
    [InlineData("SELECT lower(ship) AS name, count(*) AS run_count FROM runs")]
    [InlineData("SELECT ship, (SELECT count(*) FROM legs) AS leg_count FROM runs")]
    [InlineData("SELECT ship FROM runs WHERE hours > (SELECT avg(hours) FROM runs)")]
    [InlineData("SELECT 'ship', NULL, 3 AS x, count(*) AS run_count FROM runs")]
    [InlineData("SELECT ship, 'sum(x)' AS note FROM runs -- count(*)")]
    [InlineData("SELECT ship FROM runs")]
    public void BareColumnBesideFold_NoBareColumnBesideAFold_IsNone(string sql)
    {
        Assert.Null(QueryColumns.BareColumnBesideFold(sql, QueryViews.Aggregates));
    }
}
