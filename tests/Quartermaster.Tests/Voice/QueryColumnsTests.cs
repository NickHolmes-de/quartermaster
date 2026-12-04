using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.Voice;

/// <summary>
/// Which of a query's result columns is one call of a function that gives a store's name (ADR 0036): only the call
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
}
