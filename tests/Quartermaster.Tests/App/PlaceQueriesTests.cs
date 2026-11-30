using Quartermaster.App;
using Quartermaster.Places;
using Quartermaster.Tests.Places;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.App;

/// <summary>
/// The store of places as the LLM's tools, against a made-up store. Every field of the store the allow-list does not
/// name carries a marker value, and no result may hold one, nor an entity name (DATA-17).
/// </summary>
public sealed class PlaceQueriesTests
{
    private const string AtLowport = "lowport_all-001";

    private PlaceIndex? _index = new(Marked(TestPlaces.Store()));
    private bool _stale;
    private string? _stop = AtLowport;

    private PlaceQueries Queries => new(() => _index, () => _stale, () => _stop);

    [Fact]
    public void WhereIs_AMisspeltName_FindsThePlace_WithItsDistanceFromThePlayer()
    {
        var result = Queries.WhereIs("Haldon Point");

        Assert.Equal("Lowport", result.PlayerAt);
        var place = Assert.Single(result.Places);
        Assert.Equal(("Halden Point", "station", "Ostrin", "Ostrin", "880 km", (string?)null), (place.Place, place.Kind, place.At, place.System, place.Distance, place.AlsoAt));
        Assert.Equal(["vehicle_services"], place.Services);
        Assert.Null(result.Notes);
        NoMarker(Answers.Bounded(result));
    }

    [Fact]
    public void WhereIs_APlaceOnTheSameBody_GivesNoDistance_OnlyTheBody()
    {
        var place = Assert.Single(Queries.WhereIs("Kesh Gateway").Places);

        Assert.Equal(("Ostrin II", null, "Ostrin II"), (place.At, place.Distance, place.AlsoAt));
    }

    [Fact]
    public void WhereIs_ANameInTwoSystems_GivesEach_WithADistanceOnlyInThePlayers()
    {
        var places = Queries.WhereIs("Corvid Gateway").Places;

        Assert.Equal(2, places.Count);
        Assert.Contains(places, p => p.System == "Ostrin" && p.Distance == "20 million km");
        Assert.Contains(places, p => p.System == "Tarn" && p.Distance is null);
        NoMarker(Answers.Bounded(Queries.WhereIs("Corvid Gateway")));
    }

    [Fact]
    public void WhereIs_NothingClose_SaysNoSuchPlace_AndNeverTheNameGiven()
    {
        var result = Queries.WhereIs("Zzyzx Qwerty");

        Assert.Empty(result.Places);
        Assert.Equal([PlaceQueries.NoSuchPlaceNote], result.Notes);
        Assert.DoesNotContain("Zzyzx", Answers.Bounded(result), StringComparison.Ordinal);
    }

    [Fact]
    public void WhereIs_WithThePlayersPlaceUnknown_GivesThePlace_WithoutADistance()
    {
        _stop = "MARKER_beacon_42";

        var result = Queries.WhereIs("Halden Point");

        Assert.Null(result.PlayerAt);
        Assert.Null(Assert.Single(result.Places).Distance);
        NoMarker(Answers.Bounded(result));
    }

    [Fact]
    public void NearestService_GivesTheClosestThree_AndSaysWhenItIsOfferedWhereThePlayerIs()
    {
        var result = Queries.NearestService(Services.VehicleServices);

        Assert.Equal(("vehicle_services", "Lowport"), (result.Service, result.PlayerAt));
        Assert.Equal(["Kesh Gateway", "Halden Point", "Corvid Gateway"], result.Places.Select(p => p.Place));
        Assert.Equal(("Ostrin II", null), (result.Places[0].AlsoAt, result.Places[0].Distance));
        Assert.Equal("880 km", result.Places[1].Distance);
        Assert.Equal([PlaceQueries.OfferedHereNote], result.Notes);
        NoMarker(Answers.Bounded(result));
    }

    [Fact]
    public void NearestService_NoneInTheSystem_SaysSo()
    {
        var result = Queries.NearestService(Services.Refinery);

        Assert.Empty(result.Places);
        Assert.Equal([PlaceQueries.NoneInSystemNote], result.Notes);
    }

    [Fact]
    public void NearestService_WithThePlayersPlaceUnknown_SaysSo()
    {
        _stop = null;

        var result = Queries.NearestService(Services.Medical);

        Assert.Empty(result.Places);
        Assert.Equal([PlaceQueries.NotKnownNote], result.Notes);
    }

    [Fact]
    public void AStaleStore_StillAnswers_WithTheNote()
    {
        _stale = true;

        Assert.Equal([PlaceQueries.OlderPatchNote], Queries.WhereIs("Lowport").Notes);
        Assert.Equal([PlaceQueries.OfferedHereNote, PlaceQueries.OlderPatchNote], Queries.NearestService(Services.Medical).Notes);
    }

    [Fact]
    public void NoStore_SaysNoPlaceData()
    {
        _index = null;

        Assert.Equal([PlaceQueries.NoPlaceDataNote], Queries.WhereIs("Lowport").Notes);
        Assert.Equal([PlaceQueries.NoPlaceDataNote], Queries.NearestService(Services.Medical).Notes);
    }

    [Fact]
    public void Bounded_APlaceResultOverTwoKilobytes_IsCutToFit()
    {
        var place = new PlaceResult(new string('x', 64), "station", new string('y', 64), new string('z', 64), [.. Enumerable.Repeat("vehicle_services", 40)], "1 km", null);
        var result = new WhereIsResult("Lowport", [place, place, place, place], null);

        var json = Answers.Bounded(result);

        Assert.True(System.Text.Encoding.UTF8.GetByteCount(json) <= LlmAllowList.LargestPlaceResult);
        Assert.Contains("player_at", json, StringComparison.Ordinal);
    }

    [Fact]
    public void ANameFromTheStore_IsCleanedAndCut()
    {
        var store = TestPlaces.Store();
        var named = store with { Places = [.. store.Places.Select(p => p.Key == "HaldenPoint" ? p with { Name = "Halden‮ Point" + new string('x', 80) } : p)] };
        _index = new PlaceIndex(named);

        var name = Assert.Single(Queries.NearestService(Services.Medical).Places.Concat(Queries.WhereIs("Halden").Places)).Place;

        Assert.DoesNotContain("‮", name, StringComparison.Ordinal);
        Assert.Equal(64, name.Length);
    }

    /// <summary>The store with a marker in every field the allow-list does not name: the keys, the header and the amenities the table lacks.</summary>
    private static PlaceStore Marked(PlaceStore store) => store with
    {
        Branch = "MARKERBRANCH",
        Version = "MARKERVERSION",
        Build = "MARKERBUILD",
        Places = [.. store.Places.Select(p => p with
        {
            Key = "MARKERKEY_" + p.Key,
            Parent = p.Parent is null ? null : "MARKERKEY_" + p.Parent,
            Services = [.. p.Services, "MARKERAMENITY"],
        })],
    };

    private static void NoMarker(string json)
    {
        Assert.DoesNotContain("MARKER", json, StringComparison.Ordinal);
        Assert.DoesNotContain(AtLowport, json, StringComparison.Ordinal);
        Assert.DoesNotContain("OOC_", json, StringComparison.Ordinal);
    }
}
