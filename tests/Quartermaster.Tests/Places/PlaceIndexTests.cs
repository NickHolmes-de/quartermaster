using Quartermaster.Places;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.Places;

public class PlaceIndexTests
{
    private readonly PlaceIndex _index = TestPlaces.Index();

    [Theory]
    [InlineData("Millers Rest")]
    [InlineData("miller's rest")]
    [InlineData("MILLER’S  REST!")]
    public void Find_TheNameNormalised_FindsThePlace(string said)
    {
        var found = Assert.Single(_index.Find(said));

        Assert.Equal("MillersRest", found.Key);
    }

    [Fact]
    public void Under_APlaceOfNoKnownKind_ComesLast_AndAHiddenOneNever()
    {
        var store = TestPlaces.Store();
        var odd = store.Places.Single(p => p.Key == "MillersRest") with { Key = "Odd", Name = "Aardvark Rock", Kind = PlaceKind.Place, EntityNames = [] };
        var index = new PlaceIndex(store with { Places = [.. store.Places, odd] });

        var under = index.Under(index.Get("Varra")!, kind: null, service: null);

        Assert.Equal(["Miller’s Rest", "Quiet Rest", "Aardvark Rock"], under.Select(p => p.Name));
    }

    [Fact]
    public void Find_ARomanNumeralSaidAsADigit_FindsThePlace()
    {
        Assert.Equal("Kesh", Assert.Single(_index.Find("Ostrin 2")).Key);
    }

    [Fact]
    public void Find_SomeOfTheWords_GivesTheNamesThatHoldThemShownFirst()
    {
        var found = _index.Find("rest");

        Assert.Equal(["Unplaced", "MillersRest", "Hidden"], found.Select(place => place.Key));
    }

    [Fact]
    public void Find_ANameMisheard_FindsItWithinAFifthOfItsLength()
    {
        Assert.Equal("MillersRest", Assert.Single(_index.Find("Miler's Rist")).Key);
        Assert.Equal("HaldenPoint", Assert.Single(_index.Find("Haldon Piont")).Key);
    }

    [Fact]
    public void Find_NothingCloseEnough_GivesNone()
    {
        Assert.Empty(_index.Find("Wholly Elsewhere"));
        Assert.Empty(_index.Find("  ' "));
    }

    [Fact]
    public void Find_ANameLongerThan64Characters_GivesNone()
    {
        Assert.Empty(_index.Find("Halden Point " + new string('x', 60)));
    }

    [Fact]
    public void Find_ANameTwoPlacesShare_GivesBothEachWithItsSystem()
    {
        var found = _index.Find("Corvid Gateway");

        Assert.Equal(2, found.Count);
        Assert.Equal(["Ostrin", "Tarn"], found.Select(place => _index.Describe(place).System!.Key).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Find_ManyMatches_GivesEveryOneForTheAllowListToCap()
    {
        var gateways = _index.Store.Places.Count(p => p.Name.Split(' ').Contains("Gateway", StringComparer.Ordinal));

        Assert.Equal(gateways, _index.Find("gateway").Count);
    }

    [Fact]
    public void Describe_APlace_GivesItsKindWhatItIsOnItsSystemAndItsKnownServices()
    {
        var description = _index.Describe(_index.Get("MillersRest")!);

        Assert.Equal(PlaceKind.Outpost, description.Place.Kind);
        Assert.Equal("Varra", description.On?.Name);
        Assert.Equal("Ostrin", description.System?.Key);
        Assert.Equal([Services.LandingPad], description.Services);
    }

    [Fact]
    public void Describe_APlaceWhoseParentIsItsSystem_GivesNothingItIsOn()
    {
        var description = _index.Describe(_index.Get("OstrinStar")!);

        Assert.Null(description.On);
        Assert.Equal("Ostrin", description.System?.Key);
    }

    [Fact]
    public void PlayerAt_NoStart_IsTheStopsPlace_OrNoneWithNoStop()
    {
        Assert.Equal("Lowport", _index.PlayerAt(null, "lowport_all-001", null)?.Key);
        Assert.Null(_index.PlayerAt(null, "MISSION_QT_Beacon_42", null));
        Assert.Null(_index.PlayerAt(null, null, null));
    }

    [Theory]
    [InlineData("Lowport", "Lowport")]
    [InlineData("LOWPORT ", "Lowport")]
    [InlineData("Ostrin II", "Kesh")]
    [InlineData("Varra", "Varra")]
    [InlineData("Millers Rest", "MillersRest")]
    public void PlayerAt_AStart_FoundByItsExactNormalisedName_WinsOverTheStop(string start, string key) =>
        Assert.Equal(key, _index.PlayerAt(start, "halden_point", null)?.Key);

    [Theory]
    [InlineData("Lowprt")]
    [InlineData("Low")]
    [InlineData("Ostrin")]
    [InlineData("Tarn")]
    [InlineData("Ostrin System")]
    public void PlayerAt_AStartThatIsNoPlace_IsNotKnown_EvenWithAStop(string start) =>
        Assert.Null(_index.PlayerAt(start, "lowport_all-001", null));

    [Fact]
    public void PlayerAt_AStartTwoSystemsShare_IsTheOneInTheTargetsSystem_ElseTheStops()
    {
        Assert.Equal("CorvidGatewayTarn", _index.PlayerAt("Corvid Gateway", "lowport_all-001", "corvid_gateway_tarn")?.Key);
        Assert.Equal("CorvidGatewayOstrin", _index.PlayerAt("Corvid Gateway", "corvid_gateway_tarn", "halden_point")?.Key);
        Assert.Equal("CorvidGatewayOstrin", _index.PlayerAt("Corvid Gateway", "lowport_all-001", "MISSION_QT_Beacon_42")?.Key);
        Assert.Equal("CorvidGatewayTarn", _index.PlayerAt("Corvid Gateway", "corvid_gateway_tarn", null)?.Key);
        Assert.Null(_index.PlayerAt("Corvid Gateway", null, null));
        Assert.Null(_index.PlayerAt("Corvid Gateway", "MISSION_QT_Beacon_42", "MISSION_QT_Beacon_43"));
    }

    [Fact]
    public void ForEntity_AnEntityNameAnyCase_GivesItsPlace()
    {
        Assert.Equal("KeshGateway", _index.ForEntity("ooc_kesh_gateway")?.Key);
        Assert.Null(_index.ForEntity("MISSION_QT_Beacon_42"));
        Assert.Null(_index.ForEntity(null));
    }

    [Fact]
    public void Nearest_AService_GivesThePlacesInTheSystemClosestFirstWithTheirDistances()
    {
        var nearby = _index.Nearest(_index.Get("HaldenPoint")!, Services.VehicleServices);

        Assert.Equal(["Lowport", "KeshGateway", "CorvidGatewayOstrin"], nearby.Take(3).Select(n => n.Description.Place.Key));
        Assert.Equal("880 km", Figures.Kilometres(Assert.IsType<Away>(nearby[0].Proximity.Value).Metres));
        Assert.Equal("Kesh", nearby[0].Description.On?.Key);
    }

    [Fact]
    public void Nearest_APlaceAroundTheSameBody_GivesNoDistanceButTheBody()
    {
        var nearby = _index.Nearest(_index.Get("Lowport")!, Services.VehicleServices);

        Assert.Equal("KeshGateway", nearby[0].Description.Place.Key);
        Assert.Equal("Kesh", Assert.IsType<AlsoAt>(nearby[0].Proximity.Value).Body.Key);
        Assert.Equal("HaldenPoint", nearby[1].Description.Place.Key);
        Assert.IsType<Away>(nearby[1].Proximity.Value);
    }

    [Fact]
    public void Nearest_LeavesOutOtherSystemsAndPlacesWithNoPosition()
    {
        var nearby = _index.Nearest(_index.Get("CorvidGatewayTarn")!, Services.VehicleServices);

        Assert.Empty(nearby);
        Assert.DoesNotContain(
            _index.Nearest(_index.Get("MillersRest")!, Services.VehicleServices),
            n => n.Description.Place.Key == "Unplaced");
    }

    [Fact]
    public void Nearest_AnUnknownServiceOrAPlaceWithNoPosition_GivesNone()
    {
        Assert.Empty(_index.Nearest(_index.Get("HaldenPoint")!, "Buy Hats"));
        Assert.Empty(_index.Nearest(_index.Get("Unplaced")!, Services.VehicleServices));
    }
}
