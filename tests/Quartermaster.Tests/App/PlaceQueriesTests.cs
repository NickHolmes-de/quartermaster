using Quartermaster.App;
using Quartermaster.Ledger;
using Quartermaster.Places;
using Quartermaster.Tests.Places;
using Quartermaster.Text;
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
    private string? _jurisdiction = "People's Alliance";
    private string? _start;

    private PlaceQueries Queries => new(() => _index, () => _stale, () => new TripNow(null, false, _stop, null, null, null, _jurisdiction, Start: _start));

    [Fact]
    public void WhereIs_AMisspeltName_FindsThePlace_WithItsDistanceFromThePlayer()
    {
        var result = Queries.WhereIs("Haldon Point");

        Assert.Equal("Lowport", result.PlayerAt);
        var place = Assert.Single(result.Places);
        Assert.Equal(("Halden Point", "station", "Ostrin", "Ostrin", "880 km", (string?)null), (place.Place, place.Kind, place.At, place.System, place.Distance, place.AlsoAt));
        Assert.Equal(["vehicle_services"], place.Services);
        Assert.Null(result.Notes);
        NoMarker(LlmAllowList.Bounded(result));
    }

    [Fact]
    public void WhereIs_GivesTheFirstPlacesOwnDescription_AndNoOtherTool()
    {
        var store = TestPlaces.Store();
        _index = new PlaceIndex(store with
        {
            Places = [.. store.Places.Select(p => p.Name == "Corvid Gateway" ? p with { Description = "A gate‮ station on the edge." } : p)],
        });

        var places = Queries.WhereIs("Corvid Gateway").Places;

        Assert.Equal("A gate station on the edge.", places[0].Description);
        Assert.Null(places[1].Description);
        Assert.All(Queries.Nearest([Services.VehicleServices], null).Places, p => Assert.Null(p.Description));
        Assert.Null(Queries.Distance("Corvid Gateway", "Halden Point").FromPlace?.Description);
    }

    [Theory]
    [InlineData("A gate station. Built 40 years ago, it guards the jump. Its lights never dim.", "A gate station. Its lights never dim.")]
    [InlineData("A gate station, 40 years old.", null)]
    [InlineData("A gate station. Forty years old.", "A gate station. Forty years old.")]
    public void Description_LeavesOutEachSentenceWithADigit(string stored, string? sent) =>
        Assert.Equal(sent, PlaceQueries.Description(TestPlaces.Store().Places[0] with { Description = stored }));

    [Fact]
    public void Description_ALongOne_IsCutAtThreeHundred() =>
        Assert.Equal(GameText.LongestDescription, PlaceQueries.Description(TestPlaces.Store().Places[0] with { Description = new string('x', 400) })!.Length);

    [Fact]
    public void WhereIs_APlaceOnTheSameBody_GivesNoDistance_OnlyTheBody()
    {
        var place = Assert.Single(Queries.WhereIs("Kesh Gateway").Places);

        Assert.Equal(("Ostrin II", null, "Ostrin II"), ((string?)place.At, place.Distance, (string?)place.AlsoAt));
    }

    [Fact]
    public void WhereIs_ANameInTwoSystems_GivesEach_WithADistanceOnlyInThePlayers()
    {
        var places = Queries.WhereIs("Corvid Gateway").Places;

        Assert.Equal(2, places.Count);
        Assert.Contains(places, p => p.System == "Ostrin" && p.Distance == "20 million km");
        Assert.Contains(places, p => p.System == "Tarn" && p.Distance is null);
        NoMarker(LlmAllowList.Bounded(Queries.WhereIs("Corvid Gateway")));
    }

    [Fact]
    public void WhereIs_NothingClose_SaysNoSuchPlace_AndNeverTheNameGiven()
    {
        var result = Queries.WhereIs("Zzyzx Qwerty");

        Assert.Empty(result.Places);
        Assert.Equal([PlaceQueries.NoSuchPlaceNote], result.Notes);
        Assert.DoesNotContain("Zzyzx", LlmAllowList.Bounded(result), StringComparison.Ordinal);
    }

    [Fact]
    public void WhereIs_WithThePlayersPlaceUnknown_GivesThePlace_WithoutADistance()
    {
        _stop = "MARKER_beacon_42";

        var result = Queries.WhereIs("Halden Point");

        Assert.Null(result.PlayerAt);
        Assert.Null(Assert.Single(result.Places).Distance);
        NoMarker(LlmAllowList.Bounded(result));
    }

    [Fact]
    public void EveryTool_ARoutesStart_IsWhereThePlayerIs_OverTheStop()
    {
        _start = "Halden Point";

        Assert.Equal("Halden Point", Queries.WhereAmI().Place?.Place);
        Assert.Equal("Halden Point", Queries.Nearest([Services.VehicleServices], null).PlayerAt);
        Assert.Equal("Halden Point", Queries.WhereIs("Lowport").PlayerAt);
        var distance = Queries.Distance(null, "Lowport");
        Assert.Equal(("Halden Point", "880 km"), ((string?)distance.FromPlace?.Place, distance.Distance));
    }

    [Fact]
    public void EveryTool_ARoutesStartThatIsNoPlace_SaysWhereThePlayerIsIsNotKnown()
    {
        _start = "Ostrin System";

        Assert.Equal([PlaceQueries.NotKnownNote], Queries.WhereAmI().Notes);
        Assert.Equal([PlaceQueries.NotKnownNote], Queries.Nearest([Services.VehicleServices], null).Notes);
        Assert.Null(Queries.WhereIs("Lowport").PlayerAt);
        Assert.Equal([PlaceQueries.NotKnownNote], Queries.Distance(null, "Lowport").Notes);
    }

    [Fact]
    public void Nearest_SendsTheClosestThree_AndSaysWhenItIsOfferedWhereThePlayerIs()
    {
        var result = Sent(Queries.Nearest([Services.VehicleServices], null));

        Assert.Equal(["vehicle_services"], result.Services);
        Assert.Equal(((string?)null, "Lowport"), (result.Kind, result.PlayerAt));
        Assert.Equal(["Kesh Gateway", "Halden Point", "Corvid Gateway"], result.Places.Select(p => p.Place.Text));
        Assert.Equal(("Ostrin II", null), ((string?)result.Places[0].AlsoAt, result.Places[0].Distance));
        Assert.Equal("880 km", result.Places[1].Distance);
        Assert.Equal([PlaceQueries.OfferedHereNote], result.Notes);
        NoMarker(LlmAllowList.Bounded(result));
    }

    [Fact]
    public void Nearest_NearANamedPlace_RanksFromIt_AndSaysWhenItOffersTheServiceItself()
    {
        var result = Sent(Queries.Nearest([Services.VehicleServices], null, "Haldon Point"));

        Assert.Null(result.PlayerAt);
        Assert.Equal(("Halden Point", null), ((string?)result.NearPlace?.Place, result.NearPlace?.Distance));
        Assert.Equal(["Lowport", "Kesh Gateway", "Corvid Gateway"], result.Places.Select(p => p.Place.Text));
        Assert.Equal("880 km", result.Places[0].Distance);
        Assert.Equal([PlaceQueries.OfferedThereNote], result.Notes);
        NoMarker(LlmAllowList.Bounded(result));
    }

    [Fact]
    public void Nearest_NearAPlaceNotFound_SaysNoSuchPlace_AndNeverTheNameGiven()
    {
        var result = Queries.Nearest([Services.VehicleServices], null, "Zzyzx Qwerty");

        Assert.Empty(result.Places);
        Assert.Equal([PlaceQueries.NoSuchPlaceNote], result.Notes);
        Assert.DoesNotContain("Zzyzx", LlmAllowList.Bounded(result), StringComparison.Ordinal);
    }

    [Fact]
    public void Nearest_OfAKind_GivesOnlyThatKind_AndSaysWhenThePlayersPlaceIsOne()
    {
        var result = Sent(Queries.Nearest([], "station"));

        Assert.Equal("station", result.Kind);
        Assert.Empty(result.Services);
        Assert.Equal(["Kesh Gateway", "Halden Point", "Corvid Gateway"], result.Places.Select(p => p.Place.Text));
        Assert.Null(result.Notes);
        Assert.Equal([PlaceQueries.OfferedHereNote], Queries.Nearest([], "city").Notes);
        NoMarker(LlmAllowList.Bounded(result));
    }

    [Fact]
    public void Nearest_WithSeveralServices_GivesOnlyThePlacesOfferingEvery_OneOfAKind()
    {
        var both = Queries.Nearest([Services.VehicleServices, Services.Docking], null, "Halden Point");
        var station = Sent(Queries.Nearest([Services.VehicleServices], "station", "Lowport"));

        Assert.Equal(["Kesh Gateway"], both.Places.Select(p => p.Place.Text));
        Assert.Null(both.Notes);
        Assert.Equal(["Kesh Gateway", "Halden Point", "Corvid Gateway"], station.Places.Select(p => p.Place.Text));
        Assert.Null(station.Notes);
        Assert.Equal([PlaceQueries.NoneInSystemNote], Queries.Nearest([Services.VehicleServices, Services.Medical], "station").Notes);
        NoMarker(LlmAllowList.Bounded(both));
    }

    [Fact]
    public void PlacesAt_GivesTheShownPlacesUnderTheBody_ByKindThenName_WithWhatEachIsOn()
    {
        var result = Queries.PlacesAt("Ostrin II", null, null);

        Assert.Equal(("Ostrin II", "planet"), (result.BodyPlace?.Place, result.BodyPlace?.Kind));
        Assert.Null(result.BodyPlace?.Distance);
        Assert.Equal(["Varra", "Lowport", "Kesh Gateway", "Miller’s Rest", "Quiet Rest"], result.Places.Select(p => p.Place.Text));
        Assert.Equal(["moon", "city", "station", "outpost", "outpost"], result.Places.Select(p => p.Kind));
        Assert.Equal([null, null, null, "Varra", "Varra"], result.Places.Select(p => (string?)p.At));
        Assert.Null(result.More);
        Assert.Null(result.Notes);
        NoMarker(LlmAllowList.Bounded(result));
    }

    [Fact]
    public void PlacesAt_ByKindAndService_FiltersBoth()
    {
        Assert.Equal(["Miller’s Rest", "Quiet Rest"], Queries.PlacesAt("Ostrin II", "outpost", null).Places.Select(p => p.Place.Text));
        Assert.Equal(["Lowport", "Kesh Gateway", "Quiet Rest"], Queries.PlacesAt("Ostrin II", null, Services.VehicleServices).Places.Select(p => p.Place.Text));
        var station = Queries.PlacesAt("Ostrin II", "station", Services.Docking);
        Assert.Equal(["Kesh Gateway"], station.Places.Select(p => p.Place.Text));
        Assert.Equal(("station", "docking"), (station.Kind, station.Service));
    }

    [Fact]
    public void PlacesAt_TheSystem_HoldsTheStationsAroundItsStar_EachAtWhatItIsOn()
    {
        var result = Queries.PlacesAt("Ostrin", "station", null);

        Assert.Equal(["Corvid Gateway", "Far Yard", "Halden Point", "Kesh Gateway"], result.Places.Select(p => p.Place.Text));
        Assert.Equal(["Ostrin", "Ostrin", "Ostrin", "Ostrin II"], result.Places.Select(p => (string?)p.At));
    }

    [Fact]
    public void PlacesAt_OverTheCap_GivesEveryPlace_AndTheAllowListSendsTenAndCountsTheRest()
    {
        var store = TestPlaces.Store();
        _index = new PlaceIndex(store with
        {
            Places =
            [
                .. store.Places,
                .. Enumerable.Range(0, 14).Select(i => store.Places.Single(p => p.Key == "MillersRest") with
                {
                    Key = $"Outpost{i:D2}",
                    Name = $"Outpost {i:D2}",
                    EntityNames = [],
                }),
            ],
        });

        var all = Queries.PlacesAt("Varra", "outpost", null);
        var result = Sent(all);

        Assert.Equal((16, (int?)null), (all.Places.Count, all.More));
        Assert.Equal(LlmAllowList.MostPlacesAt, result.Places.Count);
        Assert.Equal(16 - LlmAllowList.MostPlacesAt, result.More);
        Assert.Equal("16", result.Count);
        Assert.Contains("\"more\":6", LlmAllowList.Bounded(all), StringComparison.Ordinal);
    }

    [Fact]
    public void PlacesAt_NotFound_OrNoStore_SaysSo_AndNeverTheNameGiven()
    {
        var result = Queries.PlacesAt("Zzyzx Qwerty", null, null);

        Assert.Null(result.BodyPlace);
        Assert.Equal([PlaceQueries.NoSuchPlaceNote], result.Notes);
        Assert.DoesNotContain("Zzyzx", LlmAllowList.Bounded(result), StringComparison.Ordinal);
        _index = null;
        Assert.Equal([PlaceQueries.NoPlaceDataNote], Queries.PlacesAt("Varra", null, null).Notes);
    }

    [Fact]
    public void Bounded_APlacesAtResultOverTwoKilobytes_IsCutToFit_AndCountsWhatWasCut()
    {
        var place = new PlaceUnderResult(GameName.Of(new string('x', 64)), "point of interest", GameName.Of(new string('y', 64)));
        var result = new PlacesAtResult(null, null, null, [.. Enumerable.Repeat(place, 10)], 2, null);

        var json = LlmAllowList.Bounded(result);

        Assert.True(System.Text.Encoding.UTF8.GetByteCount(json) <= LlmAllowList.LargestPlaceResult);
        using var parsed = System.Text.Json.JsonDocument.Parse(json);
        var kept = parsed.RootElement.GetProperty("places").GetArrayLength();
        Assert.Equal(12 - kept, parsed.RootElement.GetProperty("more").GetInt32());
    }

    [Fact]
    public void WhereAmI_GivesTheLastJumpsPlace_WithItsDescription_AndTheJurisdiction()
    {
        var store = TestPlaces.Store();
        _index = new PlaceIndex(Marked(store with { Places = [.. store.Places.Select(p => p.Key == "Lowport" ? p with { Description = "A made-up city." } : p)] }));

        var result = Queries.WhereAmI();

        Assert.Equal(("Lowport", "city", "Ostrin II", "Ostrin"), (result.Place?.Place, result.Place?.Kind, result.Place?.At, result.Place?.System));
        Assert.Equal(("A made-up city.", (string?)null), (result.Place?.Description, result.Place?.Distance));
        Assert.Equal("People's Alliance", result.Jurisdiction);
        Assert.Null(result.Notes);
        NoMarker(System.Text.Json.JsonSerializer.Serialize(result, LlmJson.Default.WhereAmIResult));
    }

    [Fact]
    public void WhereAmI_AStopTheStoreDoesntKnow_SaysSo_WithTheJurisdictionStill()
    {
        _stop = "MARKER_beacon_42";
        _jurisdiction = "Ungoverned‮" + new string('x', 80);

        var result = Queries.WhereAmI();

        Assert.Null(result.Place);
        Assert.Equal([PlaceQueries.NotKnownNote], result.Notes);
        Assert.Equal(64, result.Jurisdiction?.Text.Length);
        Assert.StartsWith("Ungovernedx", result.Jurisdiction, StringComparison.Ordinal);
        NoMarker(System.Text.Json.JsonSerializer.Serialize(result, LlmJson.Default.WhereAmIResult));
    }

    [Fact]
    public void WhereAmI_NoJumpNoJurisdictionOrNoStore_SaysWhatIsNotKnown()
    {
        (_stop, _jurisdiction, _stale) = (null, null, true);
        Assert.Equal(new WhereAmIResult(null, null, [PlaceQueries.NotKnownNote, PlaceQueries.OlderPatchNote]).Notes, Queries.WhereAmI().Notes);
        Assert.Null(Queries.WhereAmI().Jurisdiction);

        _index = null;
        Assert.Equal([PlaceQueries.NoPlaceDataNote], Queries.WhereAmI().Notes);
    }

    [Fact]
    public void Kinds_AreEachAPlaceKind()
    {
        Assert.All(LlmTools.Kinds, kind => Assert.NotNull(PlaceKind.FromTool(kind)));
        Assert.Equal(PlaceKind.JumpPoint, PlaceKind.FromTool("jump_point"));
        Assert.Null(PlaceKind.FromTool("spaceport"));
    }

    [Fact]
    public void Distance_TwoNamedPlaces_GivesBothAndTheDistanceBetween()
    {
        var result = Queries.Distance("Halden Point", "Lowport");

        Assert.Equal(("Halden Point", "Lowport"), (result.FromPlace?.Place, result.ToPlace?.Place));
        Assert.Equal(("880 km", (string?)null, (string?)null), (result.Distance, result.AlsoAt, result.FromPlace?.Distance));
        Assert.Null(result.Notes);
        NoMarker(LlmAllowList.Bounded(result));
    }

    [Fact]
    public void Distance_FromLeftOut_IsFromWhereThePlayerIs()
    {
        var result = Queries.Distance(null, "Haldon Point");

        Assert.Equal(("Lowport", "Halden Point"), (result.FromPlace?.Place, result.ToPlace?.Place));
        Assert.Equal("880 km", result.Distance);
        Assert.Null(result.Notes);
        NoMarker(LlmAllowList.Bounded(result));
    }

    [Fact]
    public void Distance_FromLeftOut_WithThePlayersPlaceUnknown_GivesThePlace_AndSaysSo()
    {
        _stop = "MARKER_beacon_42";

        var result = Queries.Distance(null, "Halden Point");

        Assert.Null(result.FromPlace);
        Assert.Equal(("Halden Point", (string?)null), (result.ToPlace?.Place, result.Distance));
        Assert.Equal([PlaceQueries.NotKnownNote], result.Notes);
        NoMarker(LlmAllowList.Bounded(result));
    }

    [Fact]
    public void Distance_OnOneBody_GivesTheBodyAndNoDistance()
    {
        var result = Queries.Distance("Lowport", "Kesh Gateway");

        Assert.Equal((null, "Ostrin II"), (result.Distance, (string?)result.AlsoAt));
    }

    [Fact]
    public void Distance_ANameTwoSystemsShare_TakesTheOneBesideTheOtherPlace()
    {
        var result = Queries.Distance("Corvid Gateway", "Halden Point");

        Assert.Equal(("Ostrin", "20 million km"), (result.FromPlace?.System, result.Distance));
        Assert.Null(result.Notes);
    }

    [Fact]
    public void Distance_InDifferentSystems_GivesNoDistance_AndSaysSo()
    {
        var result = Queries.Distance("Tarn", "Halden Point");

        Assert.Null(result.Distance);
        Assert.Equal([PlaceQueries.DifferentSystemsNote], result.Notes);
    }

    [Fact]
    public void Distance_ANameNotFound_GivesTheOtherPlace_AndSaysNoSuchPlace()
    {
        _stale = true;

        var result = Queries.Distance("Zzyzx Qwerty", "Lowport");

        Assert.Null(result.FromPlace);
        Assert.Equal("Lowport", result.ToPlace?.Place);
        Assert.Equal([PlaceQueries.NoSuchPlaceNote, PlaceQueries.OlderPatchNote], result.Notes);
        Assert.DoesNotContain("Zzyzx", LlmAllowList.Bounded(result), StringComparison.Ordinal);
        _index = null;
        Assert.Equal([PlaceQueries.NoPlaceDataNote], Queries.Distance("Lowport", "Halden Point").Notes);
    }

    [Fact]
    public void Nearest_NoneInTheSystem_SaysSo()
    {
        var result = Queries.Nearest([Services.Refinery], null);

        Assert.Empty(result.Places);
        Assert.Equal([PlaceQueries.NoneInSystemNote], result.Notes);
    }

    [Fact]
    public void Nearest_WithThePlayersPlaceUnknown_SaysSo()
    {
        _stop = null;

        var result = Queries.Nearest([Services.Medical], null);

        Assert.Empty(result.Places);
        Assert.Equal([PlaceQueries.NotKnownNote], result.Notes);
    }

    [Fact]
    public void AStaleStore_StillAnswers_WithTheNote()
    {
        _stale = true;

        Assert.Equal([PlaceQueries.OlderPatchNote], Queries.WhereIs("Lowport").Notes);
        Assert.Equal([PlaceQueries.OfferedHereNote, PlaceQueries.OlderPatchNote], Queries.Nearest([Services.Medical], null).Notes);
    }

    [Fact]
    public void NoStore_SaysNoPlaceData()
    {
        _index = null;

        Assert.Equal([PlaceQueries.NoPlaceDataNote], Queries.WhereIs("Lowport").Notes);
        Assert.Equal([PlaceQueries.NoPlaceDataNote], Queries.Nearest([Services.Medical], null).Notes);
    }

    [Fact]
    public void Bounded_APlaceResultOverTwoKilobytes_IsCutToFit()
    {
        var place = new PlaceResult(GameName.Of(new string('x', 64)), "station", GameName.Of(new string('y', 64)), GameName.Of(new string('z', 64)), [.. Enumerable.Repeat("vehicle_services", 40)], "1 km", null);
        var result = new WhereIsResult(GameName.Of("Lowport"), [place, place, place, place], null);

        var json = LlmAllowList.Bounded(result);

        Assert.True(System.Text.Encoding.UTF8.GetByteCount(json) <= LlmAllowList.LargestPlaceResult);
        Assert.Contains("player_at", json, StringComparison.Ordinal);
    }

    [Fact]
    public void ANameFromTheStore_IsCleanedAndCut()
    {
        var store = TestPlaces.Store();
        var named = store with { Places = [.. store.Places.Select(p => p.Key == "HaldenPoint" ? p with { Name = "Halden‮ Point" + new string('x', 80) } : p)] };
        _index = new PlaceIndex(named);

        var name = Assert.Single(Queries.Nearest([Services.Medical], null).Places.Concat(Queries.WhereIs("Halden").Places)).Place;

        Assert.DoesNotContain("‮", name, StringComparison.Ordinal);
        Assert.Equal(GameText.LongestName, name.Text.Length);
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

    /// <summary>The result as the allow-list sends it: capped and bounded, and read back.</summary>
    private static T Sent<T>(T result)
        where T : class, IToolResult<T> => System.Text.Json.JsonSerializer.Deserialize(LlmAllowList.Bounded(result), T.Json)!;

    private static void NoMarker(string json)
    {
        Assert.DoesNotContain("MARKER", json, StringComparison.Ordinal);
        Assert.DoesNotContain(AtLowport, json, StringComparison.Ordinal);
        Assert.DoesNotContain("OOC_", json, StringComparison.Ordinal);
    }
}
