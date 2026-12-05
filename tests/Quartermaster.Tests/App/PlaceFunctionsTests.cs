using System.Text.Json;
using Quartermaster.App;
using Quartermaster.Places;
using Quartermaster.Store.Queries;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.App;

/// <summary>
/// The places' functions <c>query</c> calls (ADR 0035, docs/crew-member-query.md "The Query"): <c>place_named</c>
/// matches a name by <see cref="PlaceIndex"/>' matching and leaves as a name, alone (ADR 0036); <c>distance_km</c>
/// measures from the positions in the universe's table, which no view reads.
/// </summary>
public sealed class PlaceFunctionsTests : IDisposable
{
    private static readonly PlaceIndex Places = new(new PlaceStore(PlaceStore.CurrentFormat, "LIVE", "made-up", "0.0", "0", DateTimeOffset.UnixEpoch,
    [
        new("Stanton", "Stanton", PlaceKind.System, null, true, new(0, 0, 0), [], []),
        new("Hurston", "Hurston", PlaceKind.Planet, "Stanton", true, new(1.2e10, 0, 0), [], []),
        new("Lorville", "Lorville", PlaceKind.City, "Hurston", true, new(1.2e10, 1e6, 0), ["refinery"], []),
        new("Everus", "Everus Harbor", PlaceKind.Station, "Hurston", true, new(1.2e10, 0, 1.4e6), ["refinery"], []),
        new("Arial", "Arial", PlaceKind.Moon, "Hurston", true, new(1.2e10 + 4e8, 0, 0), [], []),
        new("Millers", "Miller's Rest", PlaceKind.Outpost, "Arial", true, new(1.2e10 + 4e8, 3e5, 0), ["refinery"], []),
        new("Unplaced", "Hidden Cave", PlaceKind.PointOfInterest, "Hurston", true, null, [], []),
        new("Pyro", "Pyro", PlaceKind.System, null, true, new(0, 0, 0), [], []),
        new("Ruin", "Ruin Station", PlaceKind.Station, "Pyro", true, new(1e9, 0, 0), ["refinery"], []),
    ]));

    private readonly CrewStore _store = CrewStore.Open();
    private readonly PlaceFunctions _functions;
    private readonly QueryConnection _connection;
    private readonly StoreQueryTool _tool;

    public PlaceFunctionsTests()
    {
        _store.Write(PlacesAdapter.Rows(Places));
        var now = new StoreRows(StoreTables.Now);
        now.Add(StoreTables.State, "Lorville", "Hurston", "Stanton", null, null, null, null, null, null, null, null, StoreTables.No);
        _store.Write(now);
        _functions = PlaceFunctions.On(_store.Databases, () => Places);
        _connection = QueryViews.Open(_store.Databases, _functions.All);
        _tool = new StoreQueryTool(_connection);
    }

    public void Dispose()
    {
        _connection.Dispose();
        _functions.Dispose();
        _store.Dispose();
    }

    [Fact]
    public void PlaceNamed_FindsAMisspeltName_AsTheChartsHaveIt_AndNothingForNoPlace()
    {
        Assert.Equal(["Miller's Rest"], Values("SELECT DISTINCT place FROM places WHERE place = place_named('Miler''s Rest')"));
        Assert.Empty(Values("SELECT DISTINCT place FROM places WHERE place = place_named('Nowhere At All')"));
    }

    [Fact]
    public void PlaceNamed_SelectedAlone_LeavesAsAName()
    {
        var run = _tool.Run("SELECT place_named('Miler''s Rest') AS place");

        Assert.Null(run.Refused);
        Assert.Equal(["Miller's Rest"], Values(run));
        Assert.Contains("Miller's Rest", run.Names);
    }

    [Fact]
    public void PlaceNamed_GivesOnlyTheStoresNames()
    {
        string[] said = ["Lorvile", "everus", "Arial", "ruin", "x", "", "Miler's Rest"];
        var names = Places.Store.Places.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

        foreach (var words in said)
        {
            var given = _functions.All.Single(f => f.Name == PlaceFunctions.PlaceNamed).Body([words]);
            Assert.True(given is null || names.Contains((string)given), $"\"{words}\" gave {given}");
        }

        Assert.True(_functions.All.Single(f => f.Name == PlaceFunctions.PlaceNamed).GivesName);
        Assert.False(_functions.All.Single(f => f.Name == PlaceFunctions.DistanceKm).GivesName);
    }

    // Each named as a count, so that the refusal is for the text and not for a name with no unit.
    [Theory]
    [InlineData("SELECT 'at ' || place_named('Lorville') AS place_count")]
    [InlineData("SELECT place_named('Lorville') || '' AS place_count")]
    [InlineData("SELECT lower(place_named('Lorville')) AS place_count")]
    [InlineData("SELECT CASE WHEN 1 THEN place_named('Lorville') END AS place_count")]
    [InlineData("SELECT coalesce(place_named('Lorville'), 'none') AS place_count")]
    [InlineData("SELECT place_count FROM (SELECT place_named('Lorville') AS place_count)")]
    [InlineData("WITH n AS (SELECT place_named('Lorville') AS place_count) SELECT * FROM n")]
    public void TextBuiltAroundTheCall_IsRefused(string sql)
    {
        var run = _tool.Run(sql);

        Assert.Contains("gave text", run.Refused, StringComparison.Ordinal);
    }

    [Fact]
    public void DistanceKm_IsInAStraightLine_FromTheTablesPositions()
    {
        // About 400,000 km from Arial's outpost to Hurston's city.
        Assert.Equal(["400,000 km"], Values("SELECT distance_km('Miller''s Rest', 'Lorville') AS distance_km"));
    }

    [Fact]
    public void DistanceKm_IsNone_AcrossSystems_WithNoPosition_OrForNoPlace()
    {
        Assert.Equal([""], Values("SELECT distance_km('Ruin Station', 'Lorville') AS distance_km"));
        Assert.Equal([""], Values("SELECT distance_km('Hidden Cave', 'Lorville') AS distance_km"));
        Assert.Equal([""], Values("SELECT distance_km('Nowhere At All', 'Lorville') AS distance_km"));
    }

    [Fact]
    public void TheNearest_AsTheDescriptionWritesIt_LeavesOutWhereThePlayerIs_AndAPlaceWithNoDistance()
    {
        // Lorville, where the player is, offers a refinery too, and Ruin Station is in another system.
        Assert.Equal(
            ["Everus Harbor", "1,700 km", "Miller's Rest", "400,000 km"],
            Values("SELECT DISTINCT place, distance_km(place, (SELECT place FROM now)) AS distance_km FROM places WHERE service = 'refinery' AND distance_km > 0 ORDER BY distance_km"));
    }

    [Fact]
    public void DistanceKm_ANameInTwoSystems_IsTheOneInTheOtherPlacesSystem()
    {
        var twice = new PlaceIndex(Places.Store with
        {
            Places =
            [
                .. Places.Store.Places,
                new("NyxGatewayStanton", "Nyx Gateway", PlaceKind.JumpPoint, "Stanton", true, new(1.2e10, 5e8, 0), [], []),
                new("NyxGatewayPyro", "Nyx Gateway", PlaceKind.JumpPoint, "Pyro", true, new(1e9, 3e8, 0), [], []),
            ],
        });
        using var store = CrewStore.Open();
        store.Write(PlacesAdapter.Rows(twice));
        using var functions = PlaceFunctions.On(store.Databases, () => twice);
        using var connection = QueryViews.Open(store.Databases, functions.All);
        var tool = new StoreQueryTool(connection);

        // Ruin Station is 300,000 km from Pyro's gateway, and Lorville about 500,000 km from Stanton's, whichever is matched first.
        Assert.Equal(["300,000 km"], Values(tool.Run("SELECT distance_km('Nyx Gateway', 'Ruin Station') AS distance_km")));
        Assert.Equal(["300,000 km"], Values(tool.Run("SELECT distance_km('Ruin Station', 'Nyx Gateway') AS distance_km")));
        Assert.Equal(["500,000 km"], Values(tool.Run("SELECT distance_km('Nyx Gateway', 'Lorville') AS distance_km")));
    }

    [Fact]
    public void DistanceKm_ReadsThePositionsAgain_OnceTheUniverseIsWritten()
    {
        Assert.Equal(["400,000 km"], Values("SELECT distance_km('Miller''s Rest', 'Lorville') AS distance_km"));

        _store.Write(PlacesAdapter.Rows(new PlaceIndex(Places.Store with { Places = [.. Places.Store.Places.Select(p => p with { Position = null })] })));

        Assert.Equal([""], Values("SELECT distance_km('Miller''s Rest', 'Lorville') AS distance_km"));
    }

    [Fact]
    public void DistanceKm_ReadsThePositionsTable_NotTheStoreOfPlaces()
    {
        // The universe written again from the same places with no positions: the store of places still has them.
        var bare = new PlaceIndex(Places.Store with { Places = [.. Places.Store.Places.Select(p => p with { Position = null })] });
        _store.Write(PlacesAdapter.Rows(bare));
        using var functions = PlaceFunctions.On(_store.Databases, () => Places);
        using var connection = QueryViews.Open(_store.Databases, functions.All);

        Assert.Equal([""], Values(new StoreQueryTool(connection).Run("SELECT distance_km('Miller''s Rest', 'Lorville') AS distance_km")));
    }

    [Theory]
    [InlineData("SELECT x FROM place_positions")]
    [InlineData("SELECT x FROM universe.place_positions")]
    [InlineData("WITH places AS (SELECT x FROM universe.place_positions) SELECT * FROM places")]
    [InlineData("SELECT count(*) AS place_count FROM universe.place_positions")]
    public void NoViewReadsThePositions_AndNoQueryCan(string sql)
    {
        Assert.DoesNotContain(QueryViews.Columns, c => c.StartsWith($"{StoreTables.Universe}.{StoreTables.PlacePositions.Name}.", StringComparison.Ordinal));
        Assert.NotNull(_tool.Run(sql).Refused);
    }

    private List<string> Values(string sql)
    {
        var run = _tool.Run(sql);
        Assert.Null(run.Refused);
        return Values(run);
    }

    private static List<string> Values(StoreQueryRun run)
    {
        using var json = JsonDocument.Parse(run.Json);
        return [.. json.RootElement.GetProperty("rows").EnumerateArray().SelectMany(r => r.EnumerateArray()).Select(v => v.GetString() ?? string.Empty)];
    }
}
